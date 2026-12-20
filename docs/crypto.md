# Hashkeeper crypto spec

**Status:** v1 (draft until the first release). **Applies to:** `Hashkeeper.Crypto` (C#, NSec) and `src/dashboard/src/crypto` (TypeScript, libsodium-wrappers-sumo / WebCrypto).

This document is the single source of truth for every cryptographic operation in Hashkeeper. Both implementations must follow it byte for byte; compatibility is checked by the shared test vectors in [`tests/crypto-vectors/`](../tests/crypto-vectors/) (HK-17). Any change to a value marked **normative** below requires a new format version (see [Versioning](#versioning)).

The keywords MUST, MUST NOT, SHOULD and MAY are used as in RFC 2119.

## Decisions at a glance

Every decision below is either an established standard or follows a design that has been publicly audited (mainly Bitwarden). Hashkeeper deliberately invents no cryptography of its own.

| Decision | Choice | Basis | Review status |
|---|---|---|---|
| Password hashing | Argon2id | RFC 9106, OWASP Password Storage Cheat Sheet | standard |
| Argon2id cost | t = 3, 64 MiB, p = 1 | RFC 9106 second recommended option; p = 1 is the libsodium/NSec limit | standard minimum, can be raised later up to the §4.2 maximums |
| Password normalisation | Unicode NFKC, then UTF-8 | NIST SP 800-63B §5.1.1.2 | standard |
| Key hierarchy | random Vault Key wrapped by a key derived from the Master Password | Bitwarden Security Whitepaper | audited design |
| Subkeys from the Master Key | HKDF-SHA256, one label per purpose | RFC 5869; Bitwarden stretches its master key the same way | standard |
| Sign-in | client-derived Auth Hash, re-hashed by the server | Bitwarden Security Whitepaper | audited design |
| Encryption | XChaCha20-Poly1305 with a random 24-byte nonce | libsodium recommendation for random nonces | standard |
| Entry ID in associated data | yes | common AEAD practice; Bitwarden does not do it | our choice, low risk (§7.2) |
| Format versioning | version byte + stored KDF parameters | common practice | standard |

---

## 1. Overview

```
 Master Password ──(NFKC, UTF-8)──► Argon2id(salt, params) ──► Master Key (32 B)
                                                                   │
                                   ┌───────────────────────────────┴──────────────┐
                                   ▼                                              ▼
                  HKDF-SHA256("hashkeeper:v1:auth-hash")        HKDF-SHA256("hashkeeper:v1:vault-key-wrap")
                                   │                                              │
                                   ▼                                              ▼
                         Auth Hash (32 B) ──► server                    Wrap Key (32 B)
                         (server re-hashes it)                                    │ XChaCha20-Poly1305 unwrap
                                                                                  ▼
                                                        Vault Key (32 B, random) ──► encrypts each entry
                                                        (stored only wrapped)        (XChaCha20-Poly1305)
```

| Value | Size | Where it exists | Leaves the client? |
|---|---|---|---|
| Master Password | – | typed by the user, memory only | never |
| Master Key | 32 B | memory only, while deriving subkeys | never |
| Wrap Key | 32 B | memory only, while wrapping / unwrapping | never |
| Vault Key | 32 B | memory only, while the vault is unlocked | only wrapped |
| Wrapped Vault Key | 73 B | local vault; server (sync mode) | yes |
| Auth Hash | 32 B | memory only; sent at sign-in / registration | yes (sync mode) |
| Encrypted entry | ≥ 41 B | local vault; server (sync mode) | yes |
| KDF salt + params | – | local vault; server (sync mode) | yes (not secret) |

## 2. Primitives

| Purpose | Algorithm | Reference | C# (NSec) | TypeScript |
|---|---|---|---|---|
| Password hashing | Argon2id, version 0x13 | RFC 9106 | `PasswordBasedKeyDerivationAlgorithm.Argon2id` | `crypto_pwhash` with `crypto_pwhash_ALG_ARGON2ID13` |
| Key derivation | HKDF-SHA256 | RFC 5869 | `KeyDerivationAlgorithm.HkdfSha256` | WebCrypto `HKDF` with `SHA-256` |
| Authenticated encryption | XChaCha20-Poly1305 (IETF) | draft-irtf-cfrg-xchacha | `AeadAlgorithm.XChaCha20Poly1305` | `crypto_aead_xchacha20poly1305_ietf_*` |
| Randomness | OS CSPRNG | – | `RandomNumberGenerator` | `crypto.getRandomValues` / `randombytes_buf` |

No other algorithms are allowed. In particular, never use `Random`, `Math.random`, or a hand-rolled construction.

## 3. Encoding conventions (normative)

- **Bytes on the wire / in JSON:** standard Base64 (RFC 4648 §4, alphabet `A–Z a–z 0–9 + /`) **with** `=` padding. C#: `Convert.ToBase64String`. libsodium: `to_base64(x, base64_variants.ORIGINAL)`.
- **Bytes in the local SQLite vault:** raw `BLOB`, no encoding.
- **Bytes in test vectors:** lowercase hex, for readability.
- **Text to bytes:** UTF-8 without BOM.
- **Label strings** (HKDF `info`, AEAD associated data) are ASCII and used exactly as written here, without a terminating null byte.
- **Multi-byte integers:** there are none in v1 formats. If added later, they MUST be little-endian.

## 4. Master Key derivation (normative)

```
masterKey = Argon2id(password = UTF8(NFKC(masterPassword)), salt, t, m, p = 1, length = 32)
```

The Master Key is never used directly as an encryption key; it is only the input for the subkeys in §5.

### 4.1 Password normalisation

The Master Password MUST be normalised to Unicode **NFKC** (as recommended by NIST SP 800-63B §5.1.1.2) and then encoded as UTF-8. It MUST NOT be trimmed, lower-cased or otherwise altered.

- C#: `Encoding.UTF8.GetBytes(password.Normalize(NormalizationForm.FormKC))`, then use the `ReadOnlySpan<byte>` overload of `DeriveBytes` (not the `string` overload).
- TS: `new TextEncoder().encode(password.normalize("NFKC"))`.

Without normalisation, the same password typed on different systems (e.g. `ą` as one code point vs. `a` + combining ogonek) would produce different keys.

### 4.2 Parameters

| Parameter | v1 default | Constraints |
|---|---|---|
| Iterations `t` (NSec `NumberOfPasses`, libsodium `opslimit`) | **3** | 3 ≤ `t` ≤ 16 |
| Memory `m` (NSec `MemorySize` in KiB) | **65 536 KiB** (64 MiB) | 65 536 KiB ≤ `m` ≤ 1 048 576 KiB (1 GiB) |
| libsodium `memlimit` (bytes) | **67 108 864** | = `m` × 1024 |
| Parallelism `p` | **1** | MUST be 1 (libsodium and NSec support only 1) |
| Salt | **16 bytes**, random | exactly 16 (NSec and `crypto_pwhash_SALTBYTES`) |
| Output length | **32 bytes** | – |

Defaults follow the RFC 9106 "second recommended option" (t = 3, 64 MiB), with p = 1 because that is all libsodium supports. Measured: ~65 ms on a desktop CPU with NSec; expect several times longer in the browser (WebAssembly).

- The salt is generated once, when the vault is created, and regenerated on every Master Password change.
- `t`, `m` and the salt are stored next to the wrapped Vault Key (local vault metadata; on the server they are returned by `/auth/prelogin`) so the defaults can be raised later without breaking existing vaults. Implementations MUST derive with the **stored** parameters, not the current defaults.
- Implementations MUST reject stored parameters below the minimums above (protects against a malicious server downgrading the KDF).
- Implementations MUST also reject stored parameters above the maximums, so a malicious server cannot make unlock hang or run out of memory. The maximums leave room to raise the defaults.

### 4.3 Stored KDF descriptor

```json
{
  "kdf": "argon2id",
  "iterations": 3,
  "memoryKiB": 65536,
  "parallelism": 1,
  "salt": "<16 bytes, base64>"
}
```

Salt generation and Master Key derivation are implemented by `Argon2idMasterKeyDeriver` in `Hashkeeper.Crypto` (HK-15).

## 5. Subkey derivation: Auth Hash and Wrap Key (normative)

```
authHash = HKDF-SHA256(IKM = masterKey, salt = "" (empty), info = "hashkeeper:v1:auth-hash",      L = 32)
wrapKey  = HKDF-SHA256(IKM = masterKey, salt = "" (empty), info = "hashkeeper:v1:vault-key-wrap", L = 32)
```

- The empty salt is equivalent to 32 zero bytes (RFC 5869 §2.2). The Master Key is already uniformly random, so no extra salt is needed.
- C#: `KeyDerivationAlgorithm.HkdfSha256.DeriveBytes(masterKey, ReadOnlySpan<byte>.Empty, info, 32)`.
- WebCrypto: `deriveBits({ name: "HKDF", hash: "SHA-256", salt: new Uint8Array(0), info }, ikm, 256)`, where `ikm` is the Master Key imported with `importKey("raw", masterKey, "HKDF", false, ["deriveBits"])`.
- Different `info` labels make the two outputs independent: knowing the Auth Hash reveals nothing about the Wrap Key or the Master Key.

### 5.1 Auth Hash

- The Auth Hash is sent to the server instead of any password or key (registration, sign-in, re-authentication).
- The server MUST NOT store it as-is: it re-hashes it with its own Argon2id and random per-user salt (server-side parameters are not part of this spec and may differ from the client's).
- Note: the stored verifier is still derived from the Master Password, so a leaked server database allows offline guessing of weak passwords. See the README security model.

### 5.2 Wrap Key

The Wrap Key is used only to wrap and unwrap the Vault Key (§6). It never leaves the client and is cleared right after use.

## 6. Vault Key and its wrapping (normative)

The Vault Key is **32 random bytes** from the CSPRNG, generated once when the vault is created. It never changes, even when the Master Password does (only its wrapping changes).

### 6.1 Wrap

```
nonce   = random(24)
ct||tag = XChaCha20-Poly1305-Encrypt(key = wrapKey, nonce, ad = "hashkeeper:vault-key:v1", plaintext = vaultKey)
wrapped = 0x01 || nonce || ct || tag
```

| Offset | Length | Field |
|---|---|---|
| 0 | 1 | version = `0x01` |
| 1 | 24 | nonce |
| 25 | 32 | ciphertext (encrypted Vault Key) |
| 57 | 16 | Poly1305 tag |
| | **73** | total |

### 6.2 Unwrap

1. Reject if the length is not exactly 73 bytes.
2. Reject if `wrapped[0]` is not `0x01`.
3. Decrypt with the same associated data. Reject if authentication fails.

Every rejection MUST surface as a single generic error ("wrong Master Password or corrupted vault") — the UI MUST NOT tell the user which check failed.

Implemented by `VaultKeyWrapper` in `Hashkeeper.Crypto` (HK-27).

## 7. Entry encryption (normative)

Each vault entry is encrypted **separately** with the Vault Key.

### 7.1 Plaintext

The plaintext is the UTF-8 encoding of a JSON object with the entry's secret and descriptive fields (name, login, password, URL, notes, …). The exact field set belongs to the vault model (HK-39), not to this spec: the crypto layer treats the plaintext as opaque bytes. Unknown fields MUST be preserved when an entry is re-encrypted, so older clients don't drop data written by newer ones.

The entry **ID**, version number, timestamps and the deleted flag are **not** encrypted — they are sync metadata the server needs. Everything else MUST be inside the plaintext.

### 7.2 Encrypt

```
ad        = "hashkeeper:entry:v1:" || entryId
nonce     = random(24)
ct||tag   = XChaCha20-Poly1305-Encrypt(key = vaultKey, nonce, ad, plaintext)
encrypted = 0x01 || nonce || ct || tag
```

- `entryId` is the entry's UUID in canonical lowercase form with hyphens, 36 ASCII characters (e.g. `3f2b8c1e-9a4d-4e6f-8b7a-1c2d3e4f5a6b`). C#: `id.ToString("D")`. TS: `id.toLowerCase()`.
- Binding the ID into the associated data stops a malicious server (or a corrupted database) from swapping ciphertexts between entries, e.g. showing the bank password under "Netflix".

| Offset | Length | Field |
|---|---|---|
| 0 | 1 | version = `0x01` |
| 1 | 24 | nonce |
| 25 | n | ciphertext (n = plaintext length) |
| 25 + n | 16 | Poly1305 tag |
| | **41 + n** | total |

### 7.3 Decrypt

1. Reject if the length is below 41 bytes.
2. Reject if `encrypted[0]` is not `0x01`.
3. Decrypt with `ad` built from the entry's own ID. Reject if authentication fails.

A failure MUST be reported as a corrupted entry; it MUST NOT abort decryption of the other entries.

## 8. Nonces (normative)

- Every encryption — every entry write and every Vault Key wrap — MUST use a **fresh 24-byte random nonce** from the CSPRNG. Re-encrypting an unchanged entry also gets a new nonce.
- Nonces MUST NOT be derived from counters, timestamps or entry IDs.
- With 192-bit nonces, the probability of a random collision is negligible for any realistic number of encryptions under one key, so no nonce tracking is needed.

## 9. Domain separation summary (normative)

| Label | Used as | Section |
|---|---|---|
| `hashkeeper:v1:auth-hash` | HKDF `info` | §5 |
| `hashkeeper:v1:vault-key-wrap` | HKDF `info` | §5 |
| `hashkeeper:vault-key:v1` | AEAD associated data | §6 |
| `hashkeeper:entry:v1:<entryId>` | AEAD associated data | §7 |
| `hashkeeper:v1:export-key` | HKDF `info` | §10.1 |
| `hashkeeper:export:v1` | AEAD associated data | §10.1 |

Each label is used for exactly one purpose. New purposes MUST get a new label.

## 10. Operations

### Create vault (first run)
1. Generate `salt` (16 B) and use the default KDF parameters.
2. Derive `masterKey` (§4), then `wrapKey` (§5); generate `vaultKey` (§6).
3. Store the KDF descriptor and `wrap(vaultKey, wrapKey)` as vault metadata.
4. Sync mode only: also derive `authHash` (§5) and register with email, `authHash`, KDF descriptor and wrapped Vault Key.

### Unlock
1. Read the KDF descriptor (locally, or from `/auth/prelogin` in the Dashboard); validate it (§4.2).
2. Derive `masterKey` and `wrapKey`, unwrap the Vault Key. On failure, show the generic error.
3. Sync mode / Dashboard: derive `authHash` and sign in.
4. Clear `masterKey` and `wrapKey` from memory; keep only `vaultKey` while unlocked.

### Change Master Password
1. Unlock with the current password (proves knowledge of it).
2. Generate a **new** salt, derive a new `masterKey` and `wrapKey` with the current default parameters.
3. Re-wrap the **same** `vaultKey` with the new `wrapKey`; entries are not re-encrypted.
4. Sync mode: derive the new `authHash` and update it on the server together with the new KDF descriptor and wrapped Vault Key, in one request.

### Lock
Clear `vaultKey` and all decrypted entries from memory.

### 10.1 Encrypted export and import (HK-52)

An export file holds all entries, protected with an **export password** the user chooses at export time (at least 12 characters). It does not depend on the Master Password or the Vault Key, so it can be imported into another vault or on another device.

1. Generate a fresh 16-byte salt and derive `passwordKey = Argon2id(exportPassword, salt)` with the current default parameters (§4, NFKC included).
2. `exportKey = HKDF-SHA256(ikm = passwordKey, salt = empty, info = "hashkeeper:v1:export-key", L = 32)`.
3. Plaintext: UTF-8 JSON `{"exportedAt": "<ISO-8601 UTC>", "entries": [{"name", "websiteUrl", "login", "password", "notes"}, …]}`, entries in the §7.1 field names.
4. `data = 0x01 || nonce (24) || XChaCha20-Poly1305(exportKey, nonce, plaintext, AD = "hashkeeper:export:v1")` with a fresh random nonce.
5. The file is UTF-8 JSON, all binary values Base64 (§3):

```json
{
  "format": "hashkeeper-export",
  "version": 1,
  "kdf": { "name": "argon2id", "iterations": 3, "memoryKiB": 65536, "parallelism": 1, "salt": "<base64>" },
  "data": "<base64>"
}
```

**Import** validates `format`, `version` and the KDF descriptor exactly as §4.2 (unknown values or parameters out of range = invalid file), derives `exportKey` and decrypts. A wrong password and a tampered file give the same error. Each entry is added as a **new** entry (new ID, version 1, encrypted with the importing vault's Vault Key as in §7); an entry whose name, website, login, password and notes all equal an existing one is skipped, so importing the same file twice adds nothing. `passwordKey`, `exportKey` and the decrypted plaintext are cleared after use (§11).

## 11. Memory hygiene

- Keys SHOULD be held in byte arrays (not strings) and cleared as soon as they are no longer needed: C# `CryptographicOperations.ZeroMemory`, TS `sodium.memzero` / `array.fill(0)`.
- The Master Password string cannot be reliably wiped in .NET or JavaScript; keep it in scope for as short a time as possible and never log it.
- Plaintext entries, keys and the Auth Hash MUST NOT be written to logs, crash reports, telemetry or `localStorage`.

## 12. Versioning

- The first byte of every ciphertext format is its version. v1 is `0x01`.
- A new version is introduced only when the format or a normative value changes. Readers MUST reject versions they don't know rather than guess.
- When v2 exists, clients SHOULD keep reading v1 and SHOULD write only v2 (re-encrypting on the next write).
- KDF parameters are versioned separately through the stored descriptor (§4.3).

## 13. Test vectors

`tests/crypto-vectors/*.json` (HK-17) MUST contain, for each section above, fixed inputs (including fixed salts and nonces) and the expected outputs in hex. Both implementations run the same files:

```json
{
  "masterKey":   [{ "password": "…", "salt": "…", "iterations": 3, "memoryKiB": 65536, "masterKey": "…" }],
  "subkeys":     [{ "masterKey": "…", "authHash": "…", "wrapKey": "…" }],
  "vaultKeyWrap":[{ "wrapKey": "…", "vaultKey": "…", "nonce": "…", "wrapped": "…" }],
  "entry":       [{ "vaultKey": "…", "entryId": "…", "plaintext": "…", "nonce": "…", "encrypted": "…" }]
}
```

Vectors MUST include a non-ASCII password (to check NFKC + UTF-8) and an empty-string plaintext. Production code never accepts a caller-supplied nonce; tests reach a fixed-nonce code path through an internal API only (`EncryptWithNonce` / `WrapWithNonce` in `Hashkeeper.Crypto`, visible to the test project only).

The vectors live in [`tests/crypto-vectors/crypto-vectors.json`](../tests/crypto-vectors/crypto-vectors.json) and are produced by [`tests/crypto-vectors/generate.mjs`](../tests/crypto-vectors/generate.mjs) (`node tests/crypto-vectors/generate.mjs`, Node.js 24.7+). The generator uses Node.js / OpenSSL plus its own HChaCha20, so the expected values do not come from NSec or libsodium, and it first checks itself against published vectors (draft-irtf-cfrg-xchacha §2.2.1 and §A.3.1, RFC 5869 test case 3, and Argon2id values from the reference C library). Regenerating only changes the file if a vector input changed, since every input is fixed. The C# check is `CryptoVectorTests` in `Hashkeeper.Crypto.Tests`; the TypeScript implementation (HK-37, HK-38) must read the same file.

## 14. Out of scope / known limitations (v1)

- **Rollback:** the server can serve an older, validly encrypted version of an entry. Detecting this would need signed vault state; not planned for v1.
- **Length leakage:** ciphertext length reveals plaintext length (roughly the length of the stored password and notes). Padding may be added in a later version.
- **Metadata:** entry count, IDs and modification times are visible to the server.
- **Recovery key, 2FA, sharing:** not covered; will extend this spec when designed.
- **Malicious Dashboard server:** cannot be mitigated by cryptography in the page itself (see README).

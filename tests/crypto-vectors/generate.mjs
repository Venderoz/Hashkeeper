// Generates crypto-vectors.json for docs/crypto.md (HK-17).
//
// The expected values come from an implementation that shares no code with Hashkeeper.Crypto
// (NSec / libsodium): Node.js built-ins backed by OpenSSL (Argon2id, HKDF-SHA256,
// ChaCha20-Poly1305) plus the small HChaCha20 below, which turns ChaCha20-Poly1305 into
// XChaCha20-Poly1305. The script first checks itself against published test vectors and
// stops if any of them fails, so a broken reference can never produce vectors.
//
// Usage (Node.js 24.7 or newer): node tests/crypto-vectors/generate.mjs

import { argon2Sync, createCipheriv, hkdfSync } from "node:crypto";
import { writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const hex = (bytes) => Buffer.from(bytes).toString("hex");
const fromHex = (s) => Buffer.from(s.replace(/[\s:]/g, ""), "hex");
const range = (start, length) => Buffer.from(Array.from({ length }, (_, i) => (start + i) & 0xff));
const ascii = (s) => Buffer.from(s, "ascii");

// ---------------------------------------------------------------- primitives (docs/crypto.md §2)

/** Master Key (§4): Argon2id v0x13 over the NFKC-normalised, UTF-8 encoded password, p = 1. */
function masterKey(password, salt, iterations, memoryKiB) {
  return argon2Sync("argon2id", {
    message: Buffer.from(password.normalize("NFKC"), "utf8"),
    nonce: salt,
    parallelism: 1,
    tagLength: 32,
    memory: memoryKiB,
    passes: iterations,
  });
}

/** Subkeys (§5): HKDF-SHA256 with an empty salt. */
const hkdf = (ikm, info) => Buffer.from(hkdfSync("sha256", ikm, Buffer.alloc(0), ascii(info), 32));

const rotl = (v, n) => ((v << n) | (v >>> (32 - n))) >>> 0;
function quarterRound(s, a, b, c, d) {
  s[a] = (s[a] + s[b]) >>> 0; s[d] = rotl(s[d] ^ s[a], 16);
  s[c] = (s[c] + s[d]) >>> 0; s[b] = rotl(s[b] ^ s[c], 12);
  s[a] = (s[a] + s[b]) >>> 0; s[d] = rotl(s[d] ^ s[a], 8);
  s[c] = (s[c] + s[d]) >>> 0; s[b] = rotl(s[b] ^ s[c], 7);
}

/** HChaCha20 (draft-irtf-cfrg-xchacha §2.2): 32-byte key + 16-byte nonce -> 32-byte subkey. */
function hchacha20(key, nonce16) {
  const s = new Uint32Array(16);
  s.set([0x61707865, 0x3320646e, 0x79622d32, 0x6b206574]);
  for (let i = 0; i < 8; i++) s[4 + i] = key.readUInt32LE(i * 4);
  for (let i = 0; i < 4; i++) s[12 + i] = nonce16.readUInt32LE(i * 4);
  for (let i = 0; i < 10; i++) {
    quarterRound(s, 0, 4, 8, 12); quarterRound(s, 1, 5, 9, 13);
    quarterRound(s, 2, 6, 10, 14); quarterRound(s, 3, 7, 11, 15);
    quarterRound(s, 0, 5, 10, 15); quarterRound(s, 1, 6, 11, 12);
    quarterRound(s, 2, 7, 8, 13); quarterRound(s, 3, 4, 9, 14);
  }
  const out = Buffer.alloc(32);
  [0, 1, 2, 3, 12, 13, 14, 15].forEach((w, i) => out.writeUInt32LE(s[w], i * 4));
  return out;
}

/** XChaCha20-Poly1305-IETF encrypt (draft §2.3): returns ciphertext || tag. */
function xchachaEncrypt(key, nonce24, aad, plaintext) {
  const subkey = hchacha20(key, nonce24.subarray(0, 16));
  const nonce12 = Buffer.concat([Buffer.alloc(4), nonce24.subarray(16, 24)]);
  const cipher = createCipheriv("chacha20-poly1305", subkey, nonce12, { authTagLength: 16 });
  cipher.setAAD(aad, { plaintextLength: plaintext.length });
  return Buffer.concat([cipher.update(plaintext), cipher.final(), cipher.getAuthTag()]);
}

/** Wrapped Vault Key (§6.1): 0x01 || nonce || ct || tag, AD "hashkeeper:vault-key:v1". */
const wrap = (wrapKey, vaultKey, nonce) =>
  Buffer.concat([Buffer.from([1]), nonce, xchachaEncrypt(wrapKey, nonce, ascii("hashkeeper:vault-key:v1"), vaultKey)]);

/** Encrypted entry (§7.2): 0x01 || nonce || ct || tag, AD "hashkeeper:entry:v1:" || entryId. */
const encryptEntry = (vaultKey, entryId, plaintext, nonce) =>
  Buffer.concat([Buffer.from([1]), nonce, xchachaEncrypt(vaultKey, nonce, ascii("hashkeeper:entry:v1:" + entryId), plaintext)]);

// ---------------------------------------------------------------- self-checks against published vectors

function check(name, actual, expected) {
  if (hex(actual) !== expected.replace(/[\s:]/g, "")) {
    console.error(`Self-check failed: ${name}\n  expected ${expected}\n  actual   ${hex(actual)}`);
    process.exit(1);
  }
  console.log(`ok  ${name}`);
}

// draft-irtf-cfrg-xchacha-03 §2.2.1
check("HChaCha20 (draft-irtf-cfrg-xchacha §2.2.1)",
  hchacha20(range(0x00, 32), fromHex("000000090000004a0000000031415927")),
  "82413b4227b27bfed30e42508a877d73a0f9e4d58a74a853c12ec41326d3ecdc");

// draft-irtf-cfrg-xchacha-03 §A.3.1: check the Poly1305 tag, which depends on every byte.
{
  const sunscreen = ascii("Ladies and Gentlemen of the class of '99: If I could offer you only one tip for the future, sunscreen would be it.");
  const out = xchachaEncrypt(range(0x80, 32), range(0x40, 24), fromHex("50515253c0c1c2c3c4c5c6c7"), sunscreen);
  check("XChaCha20-Poly1305 tag (draft-irtf-cfrg-xchacha §A.3.1)", out.subarray(out.length - 16), "c0875924c1c7987947deafd8780acf49");
}

// RFC 5869 test case 3 (empty salt and info), the HKDF mode used by §5.
check("HKDF-SHA256 (RFC 5869 test case 3)",
  Buffer.from(hkdfSync("sha256", Buffer.alloc(22, 0x0b), Buffer.alloc(0), Buffer.alloc(0), 42)),
  "8da4e775a563c18f715f802a063c5a31b8a11f5c5ee1879ec3454e5f3c738d2d9d201395faa4b61a96c8");

// Argon2id values computed with argon2-cffi (reference C library), as used in PR #10.
check("Argon2id (argon2-cffi, ASCII password)",
  masterKey("correct horse battery staple", range(0x00, 16), 3, 65536),
  "0d1a3c6523c8f06e4e0af9c515aa5b5448cfebd6838f2d52c3d8b6ef8ddc3c2e");
check("Argon2id (argon2-cffi, Polish password)",
  masterKey("Zażółć gęślą jaźń", range(0x00, 16), 3, 65536),
  "4a3cc505bc1fa23e5d815baf2983adca9291b12496654455c38f9031029e1612");

// ---------------------------------------------------------------- vectors

const mk = (comment, password, salt, iterations, memoryKiB) => ({
  comment,
  password,
  salt: hex(salt),
  iterations,
  memoryKiB,
  masterKey: hex(masterKey(password, salt, iterations, memoryKiB)),
});

const masterKeyVectors = [
  mk("ASCII password, v1 defaults", "correct horse battery staple", range(0x00, 16), 3, 65536),
  mk("Non-ASCII password (UTF-8)", "Zażółć gęślą jaźń", range(0x00, 16), 3, 65536),
  mk("NFKC: the ligature U+FB01 must give the same key as the next vector", "ﬁsh-and-chips", range(0xa0, 16), 3, 65536),
  mk("NFKC: plain 'fi', same key as the previous vector", "fish-and-chips", range(0xa0, 16), 3, 65536),
  mk("NFKC: 'a' + combining ogonek (U+0328) must give the same key as the next vector", "pąss phrase", range(0x10, 16), 3, 65536),
  mk("NFKC: precomposed U+0105, same key as the previous vector", "pąss phrase", range(0x10, 16), 3, 65536),
  mk("Stored parameters above the defaults (t = 4, 128 MiB)", "correct horse battery staple", range(0x20, 16), 4, 131072),
  mk("Empty password", "", range(0x30, 16), 3, 65536),
];

const subkeyVectors = [masterKeyVectors[0].masterKey, hex(range(0x00, 32))].map((m) => ({
  masterKey: m,
  authHash: hex(hkdf(fromHex(m), "hashkeeper:v1:auth-hash")),
  wrapKey: hex(hkdf(fromHex(m), "hashkeeper:v1:vault-key-wrap")),
}));

const wrapVector = (comment, wrapKey, vaultKey, nonce) => ({
  comment,
  wrapKey: hex(wrapKey),
  vaultKey: hex(vaultKey),
  nonce: hex(nonce),
  wrapped: hex(wrap(wrapKey, vaultKey, nonce)),
});

const vaultKeyWrapVectors = [
  wrapVector("Wrap Key from the first subkey vector", fromHex(subkeyVectors[0].wrapKey), range(0x40, 32), range(0x00, 24)),
  wrapVector("Arbitrary keys and nonce", range(0xc0, 32), range(0x60, 32), range(0x90, 24)),
];

const entryVector = (comment, vaultKey, entryId, plaintext, nonce) => ({
  comment,
  vaultKey: hex(vaultKey),
  entryId,
  plaintext: hex(plaintext),
  nonce: hex(nonce),
  encrypted: hex(encryptEntry(vaultKey, entryId, plaintext, nonce)),
});

const entryVectors = [
  entryVector("JSON entry", range(0x40, 32), "3f2b8c1e-9a4d-4e6f-8b7a-1c2d3e4f5a6b",
    Buffer.from('{"name":"Netflix","login":"user@example.test","password":"s3cret"}', "utf8"), range(0x18, 24)),
  entryVector("Empty plaintext", range(0x40, 32), "00000000-0000-4000-8000-000000000001", Buffer.alloc(0), range(0x30, 24)),
  entryVector("Non-ASCII plaintext, different entry ID", range(0x40, 32), "c0ffee00-1234-4abc-9def-0123456789ab",
    Buffer.from('{"name":"Bank","notes":"Zażółć gęślą jaźń 🔐"}', "utf8"), range(0x48, 24)),
];

const output = {
  description: "Shared crypto test vectors for docs/crypto.md v1. All byte strings are lowercase hex; " +
    "passwords are JSON strings (UTF-8) and are normalised to NFKC by the implementation under test.",
  generator: "tests/crypto-vectors/generate.mjs (Node.js built-ins / OpenSSL, independent of NSec and libsodium)",
  masterKey: masterKeyVectors,
  subkeys: subkeyVectors,
  vaultKeyWrap: vaultKeyWrapVectors,
  entry: entryVectors,
};

const file = join(dirname(fileURLToPath(import.meta.url)), "crypto-vectors.json");
writeFileSync(file, JSON.stringify(output, null, 2) + "\n");
console.log(`wrote ${file}`);

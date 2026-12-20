# Hashkeeper

A **local-first, zero-knowledge** password manager for Windows. Passwords are encrypted and decrypted **client-side only (Tray app or browser), never on the server**. Cloud sync and the web dashboard are **optional and disabled by default**. When enabled, all vault data on the server is encrypted, and the server never sees your passwords or your Master Password. Account and session data (e.g. email, device list, refresh tokens, a hashed authentication value) are stored as regular server-side records.

The project consists of three parts:

| Component | Role | Required? | Stack |
|---|---|---|---|
| **Windows App (Tray)** | Day-to-day use: quick search, copy, add / edit passwords, local audit, local encrypted vault | Yes | .NET 10, WPF, SQLite |
| **Backend API** | Accounts, sessions, storage and sync of encrypted entries | Only with sync enabled | ASP.NET Core (.NET 10), PostgreSQL |
| **Web Dashboard** | Access from anywhere, vault management, full security audit incl. breach check, devices | Only with sync enabled | Vite, React, TypeScript |

See [Tech stack](#tech-stack) for details.

---

## Operating modes

### Local mode (default)

- The vault is stored only on your computer as an encrypted file.
- No account, no network traffic, nothing leaves the device – the Tray app makes **no calls to any external API**.
- The vault is fully manageable from the Tray app (including the Vault Manager and a local audit).
- The Web Dashboard, breach checks and remote features (remote logout, device management) are unavailable.

### Sync mode (opt-in)

- Enabled explicitly by the user in the Tray settings (**Settings → Cloud sync → Enable**).
- Requires creating an account (or signing in to an existing one) on the Backend API.
- The encrypted vault is synchronized with the Backend and becomes accessible from the Web Dashboard.
- Sync can be **disabled at any time**. On disabling, the user chooses whether to:
  - keep the encrypted copy on the server (sync paused), or
  - **delete all data from the server** (the vault stays local only).

> Nothing is ever uploaded unless sync has been explicitly turned on.

### Feature availability

| Feature | Local mode | Sync mode |
|---|:---:|:---:|
| Search bar, copy to clipboard, Quick Add | ✅ | ✅ |
| Password generator | ✅ | ✅ |
| Vault Manager (view, edit, delete entries) | ✅ | ✅ |
| Local audit: weak & reused passwords (Tray) | ✅ | ✅ |
| Auto-lock | ✅ | ✅ |
| Encrypted export / import | ✅ | ✅ |
| Access from other devices | ❌ | ✅ |
| Web Dashboard | ❌ | ✅ |
| Breach check | ❌ | ✅ |
| Device management, remote logout | ❌ | ✅ |
| Server-side encrypted backup | ❌ | ✅ |

External APIs (such as Have I Been Pwned) are used **only by the Web Dashboard**. The Tray app talks only to the Hashkeeper Backend, and only when sync is enabled.

---

## How it works

```
 ┌──────────── Client: Tray app or browser ────────────┐          ┌──────── Server (optional) ────────┐
 │                                                     │          │                                   │
 │  Master Password ──Argon2id──► Master Key           │          │                                   │
 │                                   │                 │          │                                   │
 │                     decrypts ◄────┘                 │          │                                   │
 │                         │                           │  sync    │                                   │
 │                     Vault Key ──► encrypts entries ─┼─ only if ┼─►  encrypted entries              │
 │                                        │            │ enabled  │   (unreadable blobs)              │
 │                                        ▼            │          │                                   │
 │                            local encrypted vault    │          │                                   │
 └─────────────────────────────────────────────────────┘          └───────────────────────────────────┘
```

Example scenario (sync enabled):

1. In the Tray app you add a new password for Netflix.
2. The Tray app encrypts the entry locally and saves it to the local vault.
3. Since sync is enabled, the encrypted entry is uploaded to the Backend.
4. At university, you sign in to the Web Dashboard.
5. The browser downloads the encrypted data and decrypts it client-side (in JavaScript, in the browser tab) after you enter your Master Password.

With sync disabled, the flow ends at step 2.

---

## Components

### 1. Windows App (Tray)

Runs in the background. The UI appears only for a moment when needed, then disappears.

**UI:**
- **Search bar** – a global hotkey opens a slim text field in the middle of the screen. Type `net`, pick "Netflix", the password goes to the clipboard and the bar disappears.
- **Quick Add** – a small window with Name, Login, Password (+ password generator) fields and a "Save" button.
- **Vault Manager** – a regular window opened from the context menu: list of all entries with search, editing and deletion, plus a **local audit** highlighting weak and reused passwords. Works fully offline.
- **Context menu** (right-click the tray icon): Open Vault Manager, Lock vault, Sync now *(only when sync is enabled)*, Settings, Exit.
- **Unlock screen** – a simple window to enter the Master Password when the vault is locked.
- **Settings** – auto-lock timeout, hotkey, clipboard timeout, **cloud sync on/off**, API address.

**Under the hood:**
- encrypts and decrypts entries locally and stores them in an encrypted local vault file,
- clears the clipboard after 15 seconds (only if it still holds the copied password) and excludes passwords from Windows clipboard history (`Win+V`) and cloud clipboard,
- locks the vault automatically: after inactivity, on Windows lock, on sleep, or on request from the Dashboard (sync mode only),
- when sync is enabled, synchronizes encrypted entries with the Backend in the background.

### 2. Backend API (optional)

A headless server application running 24/7. Used only by users who enabled sync.

**Does:**
- registration and sign-in (optionally with 2FA / TOTP),
- session and device management (tokens, revocation),
- storage and synchronization of encrypted entries,
- notifies clients about changes (e.g. "session revoked", "vault changed"),
- full deletion of a user's data on request.

**Does not:**
- know the user's passwords or Master Password,
- perform any encryption or decryption of vault data.

### 3. Web Dashboard (optional)

A website for "spring cleaning" of your passwords and security checks. Available only for accounts with sync enabled.

- **Full vault view** – a table of all entries with search, editing and bulk deletion.
- **Security audit** – weak and reused passwords, passwords found in breaches (Have I Been Pwned), charts. All analysis runs in the browser on decrypted data. The breach check is available only here – it is the only place where Hashkeeper calls an external API.
- **Device management** – list of active sessions and remote logout / lock of a selected device.
- **Account settings** – change Master Password, 2FA, export vault, disable sync and delete server data, delete account.

---

## Security model

### Keys

1. **Master Key** = `Argon2id(Master Password, salt)` – derived only on the client, never leaves it.
2. **Vault Key** – a random key generated when the vault is created. Stored (locally and, with sync, on the server) only in a form encrypted with the Master Key.
3. **Entries** – each entry is encrypted separately with the Vault Key (XChaCha20-Poly1305).

Every encryption – of each entry and of the wrapped Vault Key – uses a **fresh random 24-byte nonce**, which is stored and transmitted together with its ciphertext. A nonce is never reused with the same key, since that would break both confidentiality and authentication. Parameters, labels and binary formats are defined in the [crypto spec](docs/crypto.md), shared by the C# and TypeScript implementations.

Thanks to the separate Vault Key, changing the Master Password only requires re-encrypting a single key, not the whole vault.

### Where encryption happens

All encryption and decryption is **client-side** – in the Tray app or in the browser (JavaScript + libsodium in the Dashboard tab). Apart from account metadata, the server only ever receives the authentication hash and encrypted blobs; the Master Password, keys and plaintext passwords never reach it.

### Sign-in without revealing the password (sync mode)

Neither the Master Password nor the Master Key is ever sent to the server. The client derives a separate **authentication hash** from the Master Key (e.g. via HKDF), which the server hashes again and compares.

This prevents **direct** disclosure of keys: a leaked server database contains no Master Key or plaintext Vault Key. It does **not** rule out offline attacks – the stored verifier is derived from the Master Password, so an attacker can try to guess the password offline. A successful guess yields the Master Key, which unwraps the Vault Key and decrypts the vault. Argon2id (on the client) and re-hashing (on the server) make each guess expensive, but a weak Master Password remains the main risk – hence a strong Master Password is essential.

### Important consequences

- **No password recovery.** Losing the Master Password means losing access to the vault. A recovery key generated at vault creation may be considered.
- **Local mode has no backup by default.** If sync is disabled, the user is responsible for backing up the local vault file (the app can offer an encrypted export).
- **Remote logout is best effort.** The server revokes the session immediately, but an offline device will lock only after it reconnects (or after its local timeout).
- **Trust in the Dashboard.** The page code is served by the server, and the Dashboard handles the Master Password. A compromised or malicious server can replace the HTML, JavaScript, CSP and SRI metadata it serves – and thereby capture the Master Password. **This cannot be mitigated by the page itself**: using the Dashboard means trusting the server that serves it. A strict CSP, Subresource Integrity and no third-party scripts only reduce unrelated risks (script injection, compromised third-party code). Users who don't want this trade-off simply keep sync disabled and use only the Tray app.
- **Have I Been Pwned** (Dashboard only) – the k-anonymity API is used: only the first 5 characters of the SHA-1 hash are sent, never the password or the full hash.

---

## Synchronization (sync mode only)

- Each entry has an ID, a version number and a modification timestamp.
- The client uploads only changed entries and downloads changes since the last sync.
- Conflicts (same entry changed on two devices) – in the MVP the newer change wins; the previous version is kept in the entry history.
- Deletions are marked with tombstones so they propagate to other devices.
- Real-time notifications (e.g. SignalR / WebSocket) – instant lock and sync after changes from another device.
- When sync is first enabled, the existing local vault is uploaded; when it is disabled, the local vault remains fully functional.

---

## Tech stack

### Cryptography

The two sides use different libraries, both built on **libsodium**: NSec (a .NET wrapper over native libsodium) in the Tray app and libsodium-wrappers-sumo (libsodium compiled to WebAssembly) in the browser. Compatibility comes from using the same algorithms, parameters and ciphertext format (defined in the crypto spec), not from sharing code.

| Purpose | Algorithm | .NET | Web |
|---|---|---|---|
| Key derivation from Master Password | Argon2id | [NSec](https://nsec.rocks/) | [libsodium-wrappers-sumo](https://www.npmjs.com/package/libsodium-wrappers-sumo) |
| Entry encryption | XChaCha20-Poly1305 | NSec | libsodium-wrappers-sumo |
| Auth hash derivation | HKDF-SHA256 | NSec | libsodium-wrappers-sumo |

Cross-language compatibility is verified by shared test vectors: data encrypted in C# must decrypt in TypeScript and vice versa.

### Windows App (Tray)

| Concern | Choice |
|---|---|
| Runtime / UI | .NET 10, WPF |
| Tray icon & context menu | [H.NotifyIcon.Wpf](https://github.com/HavenDV/H.NotifyIcon) |
| Global hotkey | Win32 `RegisterHotKey` (P/Invoke) |
| Local vault storage | SQLite (`Microsoft.Data.Sqlite`), one encrypted blob per entry |
| MVVM | [CommunityToolkit.Mvvm](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/) |
| Real-time notifications | `Microsoft.AspNetCore.SignalR.Client` (sync mode) |

### Backend API

| Concern | Choice |
|---|---|
| Framework | ASP.NET Core (.NET 10), Minimal API |
| Database / ORM | PostgreSQL, EF Core (Npgsql) |
| Authentication | Custom sign-in with client-derived auth hash (server re-hashes with Argon2id), JWT access tokens + refresh tokens stored in DB (revocation = remote logout) |
| Real-time notifications | SignalR |
| API docs | OpenAPI + [Scalar](https://github.com/scalar/scalar) |

ASP.NET Core Identity is intentionally not used – clients never send the actual password, only the derived auth hash.

### Web Dashboard

| Concern | Choice |
|---|---|
| Build tool / framework | Vite, React, TypeScript |
| API types | Generated from the Backend's OpenAPI spec ([openapi-typescript](https://openapi-ts.dev/)) |
| Data fetching | TanStack Query |
| Routing | React Router |
| UI | Tailwind CSS, shadcn/ui |
| Charts | Recharts |
| Real-time notifications | `@microsoft/signalr` |

### Testing & tooling

| Concern | Choice |
|---|---|
| .NET tests | xUnit |
| Web tests | Vitest |
| API tests | Postman collections run with Postman CLI |
| Local environment | Docker Compose (PostgreSQL + API) |
| CI | GitHub Actions (build + tests on every push) |

### Hosting (demo, optional)

| Part | Choice |
|---|---|
| Backend API + database | Azure for Students (App Service + Azure Database for PostgreSQL) |
| Web Dashboard | Azure Static Web Apps or Vercel (free tier) |

---

## Architecture

### Project dependencies

```
 Hashkeeper.Tray ──────► Hashkeeper.Crypto
        │
        └──────────────► Hashkeeper.Contracts ◄────── Hashkeeper.Api ──► PostgreSQL
                                                            │
 dashboard ── HTTP + SignalR ───────────────────────────────┤
        ▲                                                   │
        └──────── TS types generated from OpenAPI ──────────┘
```

- **Hashkeeper.Crypto** is used only by the Tray app. The API never encrypts or decrypts vault data, so it does not reference it.
- **Hashkeeper.Contracts** holds the request/response DTOs shared by the Tray app and the API.
- **dashboard** cannot reference .NET libraries: it gets API types generated from the OpenAPI spec and has its own TypeScript crypto module, kept compatible with `Hashkeeper.Crypto` by shared test vectors.

### Windows App (Tray) – MVVM

- **Views** – XAML windows (search bar, Quick Add, Vault Manager, unlock, settings). Layout only, no logic.
- **ViewModels** – window state and commands, bound to the views (CommunityToolkit.Mvvm).
- **Services** – application logic used by the ViewModels: vault access, local storage, clipboard, auto-lock, hotkey, audit, sync.

### Web Dashboard

Code is organized by feature (auth, vault, audit, devices, settings) rather than by file type.

---

## Repository structure (planned)

```
Hashkeeper/
├── src/
│   ├── Hashkeeper.Crypto/      # Crypto logic for the Tray app (.NET, NSec)
│   ├── Hashkeeper.Contracts/   # DTOs shared by Tray and API
│   ├── Hashkeeper.Tray/        # Windows app (WPF)
│   ├── Hashkeeper.Api/         # Backend API (ASP.NET Core)
│   └── dashboard/              # Web Dashboard (Vite + React + TS)
├── tests/
│   ├── Hashkeeper.Crypto.Tests/
│   ├── Hashkeeper.Tray.Tests/  # ViewModels and services
│   ├── Hashkeeper.Api.Tests/
│   ├── crypto-vectors/         # Shared C# ↔ TS test vectors
│   └── postman/                # Postman collections for API tests
├── .github/workflows/          # CI
└── docker-compose.yml
```

The detailed layout of each project will be documented once the code exists.

---

## Roadmap

**MVP – local mode**
- [x] Shared crypto module (C#) with tests and shared test vectors
- [x] Tray: create / unlock local vault, search bar, Quick Add, clipboard clearing
- [x] Vault Manager: view, edit, delete entries
- [x] Local audit: weak & reused passwords
- [x] Auto-lock (inactivity, Windows lock, sleep)
- [x] Password generator
- [x] Encrypted export / import

**Sync mode**
- [ ] Backend: registration, sign-in, storage of encrypted entries
- [ ] TypeScript crypto module with C# ↔ TS compatibility tests
- [ ] Opt-in sync in Tray (enable, pause, disable + delete server data)
- [ ] Dashboard: sign-in, vault view and editing

**Later**
- [ ] Session management and remote logout
- [ ] Dashboard security audit + Have I Been Pwned breach check
- [ ] 2FA (TOTP)
- [ ] Import from other managers (CSV, Bitwarden, KeePass)
- [ ] Recovery key

---

## Getting started

> The Windows Tray app works in **local mode** today. Sync, the Backend API and the Web Dashboard are not implemented yet.

### Requirements

- Windows 10 or 11
- [.NET 10 SDK](https://dotnet.microsoft.com/download) (`global.json` pins the version)
- Optional: Docker Desktop (PostgreSQL for the future Backend API), Node.js 24.7+ (only to regenerate the crypto test vectors)

### Build, test and run

```bash
git clone https://github.com/Venderoz/Hashkeeper.git
cd Hashkeeper
dotnet build Hashkeeper.slnx
dotnet test Hashkeeper.slnx
dotnet run --project src/Hashkeeper.Tray
```

The app starts in the system tray (bottom-right corner of the taskbar); it has no main window.

To try things out without touching your real vault, point the app at a separate file:

```bash
dotnet run --project src/Hashkeeper.Tray -- --VaultPath=C:\temp\test-vault.db
```

---

## User guide (Tray app)

### First start: create your vault

1. Start Hashkeeper. Because there is no vault yet, the **Create vault** window opens.
2. Choose a **Master Password** (at least 12 characters) and type it again to confirm. The eye button shows what you typed.
3. Click **Create vault**. Creating the vault takes a moment (the password is stretched with Argon2id).

> ⚠️ **The Master Password cannot be recovered.** Hashkeeper never stores it and has no "forgot password" option. If you lose it, the vault cannot be opened.

### Unlocking and locking

- On every later start, the **Unlock** window asks for the Master Password. A wrong password shows *Wrong Master Password.* and the vault stays locked.
- **Cancel** (or Esc) leaves Hashkeeper in the tray, locked. Unlock later with a left click on the tray icon or **Unlock vault…** in its menu.
- **Lock vault** in the tray menu locks immediately: the key is cleared from memory and every window that shows entries closes. Exiting the app also locks the vault.
- **Auto-lock:** the vault also locks by itself
  - after **15 minutes without keyboard or mouse input** anywhere in Windows (typing in other apps keeps it open; change the time in [Settings](#settings)),
  - when you **lock Windows** (Win+L), sign out, or the computer goes to **sleep** or hibernates.

  Locking with Windows always stays on. For testing, `--AutoLock:IdleMinutes=5` on the command line overrides the time from Settings.
- The tray icon's tooltip shows whether the vault is locked or unlocked.

### Everyday use: the search bar

Press **Ctrl+Shift+Space** anywhere in Windows (the default; pick your own in [Settings](#settings)), or left-click the tray icon. A search bar opens in the middle of the screen.

1. Type a few letters of an entry's name or website, e.g. `net` for Netflix.
2. Use **↑ / ↓** to pick a result.
3. Press **Enter** to copy the password, or **Ctrl+Enter** to copy the login. The bar closes; paste where you need it.

You can also click **Copy login** / **Copy password**, double-click a result (copies the password), or click the pencil to open the entry in the Vault Manager. **Esc** or clicking elsewhere hides the bar.

If nothing matches, the bar offers **Add "…" as a new entry**; **Ctrl+N** does the same at any time.

> If another app already uses the shortcut, Hashkeeper shows a notification and the shortcut does not work; pick another one in Settings, or open the bar from the tray icon.

### Clipboard safety

- A copied password or login is **cleared from the clipboard after 15 seconds** (change it in Settings), unless you copied something else in the meantime.
- Copied values are **kept out of the clipboard history (Win+V)** and are not synced to other devices through the cloud clipboard.

### Adding an entry: Quick Add

Open it with **Add entry…** in the tray menu, **Ctrl+N** in the search bar, or **+ New entry** in the Vault Manager.

- **Name** and **Password** are required; **Website**, **Login** and **Notes** (click *▸ Notes*) are optional.
- **Generate** fills in a strong random password. The **▾** button next to it sets the length (8–64) and which characters to use (uppercase letters, digits, symbols). Look-alike characters such as `l`, `I`, `O`, `0` and `1` are never used.
- A hint warns when the password is weak.
- **Save** (or Enter) stores the entry; it is immediately available in the search bar.

### Managing entries: Vault Manager

Open it with **Open Vault Manager** in the tray menu, or with the pencil next to a search result.

- **Left:** all entries, with a search box. Badges mark **weak** passwords (shorter than 12 characters or fewer than three kinds of characters) and **reused** passwords (the same password in several entries).
- **Filters** at the top: **All**, **Weak**, **Reused**, with counts. Use them to find passwords worth changing.
- **Right:** the selected entry. Edit any field and click **Save** (or **Ctrl+S**). **Copy** copies the login or password; **Generate** creates a new password for the entry.
- **Delete…** asks for confirmation before the entry is removed.
- **Esc** closes the window.

### Keyboard shortcuts

| Where | Keys | Action |
|---|---|---|
| Anywhere in Windows | **Ctrl+Shift+Space** (default, set in Settings) | Open / close the search bar (unlock window while locked) |
| Search bar | **↑ / ↓** | Select a result |
| Search bar | **Enter** / **Ctrl+Enter** | Copy password / login and close |
| Search bar | **Ctrl+N** | New entry (with the typed text as its name) |
| Search bar | **Esc** | Close |
| Quick Add, Create vault, Unlock | **Enter** / **Esc** | Save or confirm / cancel |
| Vault Manager | **Ctrl+S** / **Esc** | Save the entry / close |

### Settings

Open **Settings…** from the tray menu (it works while the vault is locked too), or click the **gear** in the Vault Manager or next to the search field. The window has three pages: **General** (the table below), **Vault** (Master Password, export and import) and **Cloud sync**. Changes apply as soon as you click **Save**, without a restart, and are kept in `settings.json` next to the vault file.

| Setting | Choices | Default |
|---|---|---|
| Search bar shortcut | click the field and press any combination with Ctrl, Alt or Win; **Reset** brings back the default | Ctrl+Shift+Space |
| Clear copied passwords after | 10 s, 15 s, 30 s, 1 min, 2 min | 15 s |
| Lock the vault after inactivity | 1, 5, 15, 30 min, 1 h, never | 15 min |
| Start with Windows | on / off | off |

- A shortcut already used by another app is refused when you save, and the old one keeps working.
- Ctrl+Alt combinations get a warning: on Polish and many other layouts Ctrl+Alt is AltGr, used to type letters such as ą or ś.
- **Change Master Password…** (vault unlocked) asks for the current password and the new one twice. Your entries stay as they are: only the key that opens the vault is protected with the new password, so the change takes a second and cannot leave entries half-converted. The old password stops working right away.
- **Cloud sync → Sync now** (also **Sync now** in the tray menu while unlocked) will start synchronization once [sync mode](#sync-mode-opt-in) is implemented; until then it says that sync is coming soon. Your vault stays on this computer.
- **Start with Windows** starts Hashkeeper at sign-in, **locked and quietly in the tray**: no window pops up; unlock it when you need it. It is per Windows user and needs no administrator rights.

### Where your data is

- The vault is a single file: `%LOCALAPPDATA%\Hashkeeper\vault.db`. Entries are encrypted inside it (see [Security model](#security-model) and [`docs/crypto.md`](docs/crypto.md)); the file is useless without the Master Password.
- **Backup – export:** Settings → **Export…** (vault unlocked) saves all entries to one `.hkexport` file, encrypted with an **export password** you choose there (at least 12 characters; it does not have to be your Master Password). Keep that password: without it the file cannot be opened. The format is described in [`docs/crypto.md`](docs/crypto.md) §10.1.
- **Restore – import:** Settings → **Import…** adds the entries of an export file to the vault you have open, on this or another computer. Entries already there with exactly the same values are skipped, so importing the same file twice adds nothing.
- Copying `vault.db` (with Hashkeeper closed) also works as a backup, but only together with the Master Password of that vault.
- **Delete the vault:** while unlocked, choose **Delete vault…** in the tray menu and enter your Master Password to confirm. The vault file and all entries are deleted permanently and *Create vault* opens, so you can start over. Enter never confirms this window; you have to click **Delete vault**.
- **Forgot the Master Password?** The vault cannot be opened or recovered. Exit Hashkeeper and delete `vault.db` to start over; all entries in it are lost.

### Not available yet

Everything in [sync mode](#sync-mode-opt-in).

---

## For developers

- **Tests:** `dotnet test Hashkeeper.slnx` runs the crypto, Tray and API tests; CI runs them on every pull request.
- **Crypto test vectors:** `node tests/crypto-vectors/generate.mjs` regenerates `tests/crypto-vectors/crypto-vectors.json` from an implementation independent of the app (see `docs/crypto.md` §13).
- **Local database for the Backend API:** `cp .env.example .env`, then `docker compose up -d`.
- **Conventions:** see [`CONTRIBUTING.md`](CONTRIBUTING.md) (branch names, commit messages, pull requests).

## License

_To be decided._

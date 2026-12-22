# e_sqlcipher.dll - vendored SQLCipher native (x64)

Replaces the deprecated `SQLitePCLRaw.lib.e_sqlcipher` NuGet package, whose entire line
was marked "legacy, no longer maintained" by its author in 2025. Building from upstream
source keeps us on current SQLCipher releases; the `SQLitePCLRaw.provider.e_sqlcipher`
package (a managed P/Invoke shim) still loads this DLL by name exactly as before.

The recipe reproduces SQLitePCL.raw's own build (github.com/ericsink/cb): the SQLCipher
amalgamation compiled with the LibTomCrypt crypto provider and AES-256-CBC, so the file
format, KDF (PBKDF2-HMAC-SHA512, 256000 iterations) and defaults are identical -
databases created under the old package open unchanged. KillerNotes and Killendar
also use this DLL; their copies are the same signed file.

## Current binary

| | |
|---|---|
| SQLCipher | 4.22.0 community (SQLite 3.55.0) |
| LibTomCrypt | 1.18.2 |
| Toolchain | llvm-mingw 20260616 (clang 22.1.8), ucrt |
| e_sqlcipher.dll sha256 | signed `e957232cbdc7c539c1046221ee958fd0e89ad6eb331d071fdea0714a1b781a2a` (unsigned build was `cea00690685a94f1f9cb4d6ebcf3a2e624c1d35b42edfd39b2010695352cf7e2`) |
| Signature | Signed and timestamped 2026-12-22 with the Open Source Developer Stephen Riley certificate. |

Source tarballs (verify before building):

| Tarball | URL | sha256 |
|---|---|---|
| sqlcipher v4.22.0 | github.com/sqlcipher/sqlcipher/archive/refs/tags/v4.22.0.tar.gz | `da37fa00352b7f95fbea49edbe564bceb6279ba780fe011caf6c3bf4d9807089` |
| libtomcrypt 1.18.2 | github.com/libtom/libtomcrypt/releases/download/v1.18.2/crypt-1.18.2.tar.xz | `96ad4c3b8336050993c5bc2cf6c057484f2b0f9f763448151567fbab5e767b84` |
| llvm-mingw 20260616 | github.com/mstorsjo/llvm-mingw/releases/download/20260616/llvm-mingw-20260616-ucrt-ubuntu-22.04-x86_64.tar.xz | `534b92e067b22a6b4441f48ae9240a3341b17825d04d577eab0cf85c44b4deda` |

## Dependency verification, December 22, 2026 (4.22.0)

[SQLCipher 4.22.0](https://www.zetetic.net/blog/2026/12/15/sqlcipher-4.22.0-and-5.0.0-rc.1-release/)
carries SQLite 3.55.0. `PBKDF2_ITER` is still 256000. The DLL and the Linux library are built with
`SQLITE_EXTRA_INIT_MUTEXED`, which SQLCipher recommends since 4.21.0. It finishes setting up before
a second connection can start, and it doesn't change the file format. The DLL is the one built and
signed for Killendar, copied by hash.

`--selftest-sqlcipher-compat <folder> create` run on the 4.20.0 build made an account album and
a password album; `open 4.22.0` on the 4.22.0 build opened both, returned identical picture bytes,
found the note through search, refused a wrong password and changed the password. Albums made by
4.22.0 open in the 4.20.0 build too. The Linux library passed the same checks in both directions.
28 album, storage, library, marks and privacy self-tests passed on the 4.22.0 Windows build.
Repeat the compat pair on every bump.

SQLite 3.55.0 refuses `CREATE`, `ALTER` and `DROP` while another statement on the same connection is
part-way through writing that table, or while that connection is still preparing a statement.
KillerShot creates its tables when an album opens, before any other statement runs on that
connection. Its one `RETURNING` insert (`AllocateCaptureId`) finishes before the next command.

Build note: copying a DLL in keeps its old timestamp, and MSBuild then keeps embedding the
previous one. Touch the file (or rebuild clean) after replacing it.

## Dependency verification, October 20, 2026

The rebuilt binary reports `4.19.0 community`, retains `kdf_iter=256000`, and passes encrypted
round trips, FTS5 search and wrong-password rejection. Existing 4.18 account and password
albums open with the new DLL; the password album's search results and bytes are preserved.
PE inspection confirms x64, the expected SQLite exports and Windows system/UCRT imports.
The app and CLI NuGet audits reported no known package vulnerabilities. NuGet does not audit
this vendored DLL. The native build emits LibTomCrypt's existing ENDIAN_LITTLE macro warning.
All 26 album/storage scenarios pass with the rebuilt DLL. Packaged extraction preserves its
hash. A native URI regression reproduces plaintext output with invalid `hexkey=ZZ` on 4.18;
4.19 rejects the same URI with SQLITE_MISUSE and creates no plaintext database.

[SQLCipher 4.19.0](https://www.zetetic.net/blog/2026/09/08/sqlcipher-4.19.0-release/)
fixes two low-risk issues affecting 4.18.0: export alias quoting and invalid `hexkey` URI handling.
The reviewed password export uses the fixed alias `rekeyed`, and the production album code
uses connection-string builder passwords with no `hexkey` use found. Those observations limit
the identified paths; they do not establish that the native library has no vulnerabilities.

Signing, timestamping and final release review remain open. No release was performed.

## Build (Linux host, cross-compiles to Windows x64)

Extract the three tarballs into one folder. Generate the amalgamation first
(needs tclsh):

```sh
cd sqlcipher-4.22.0 && ./configure --with-tempstore=yes && make sqlite3.c && cd ..
```

Then run `build-e_sqlcipher.sh` (in this folder). It compiles the amalgamation plus the
34 LibTomCrypt files SQLCipher's libtomcrypt provider needs, with the same define set
SQLitePCL.raw used, and strips the result.

## libe_sqlcipher.so (Linux x64)

The same SQLCipher and LibTomCrypt sources, crypto provider and key settings, built for the
Linux app. A library written on either system opens on the other.

| | |
|---|---|
| SQLCipher | 4.22.0 community (SQLite 3.55.0) |
| LibTomCrypt | 1.18.2 |
| Toolchain | gcc 15.2.0 (Ubuntu 15.2.0-16ubuntu1) |
| Needs | glibc 2.34 or later |
| libe_sqlcipher.so sha256 | `0f1c0d10bc369194569a25937aa1b84cc6081f2b43016c4cafdcda4808474e88` |

The library is not kept in git. `make-libe_sqlcipher.sh` builds it on every Linux package build:
it downloads the SQLCipher and LibTomCrypt tarballs above, refuses either one whose SHA-256
differs, checks `PBKDF2_ITER` is still 256000, generates the amalgamation and runs
`build-libe_sqlcipher.sh`. The sha256 above is what that build gives today, and it matches
Killendar's. `glibc-compat.h` is included into every file so the library still loads on
distributions older than the build host. The two Linux scripts and the header are kept identical
to Killendar's copies.

## Verification checklist (done for the current binary, repeat on every rebuild)

- PE32+ x64 DLL; imports limited to KERNEL32, ADVAPI32 and ucrt api-sets
- Exports include sqlite3_key, sqlite3_key_v2, sqlite3_rekey, sqlite3_open_v2
- `PBKDF2_ITER` in src/sqlcipher.c still 256000, or existing databases stop opening
- A native build of the identical sources passes a round-trip smoke test: FTS5 MATCH
  works, the file header is not plaintext, a wrong key fails with SQLITE_NOTADB,
  `PRAGMA cipher_version` reports the expected version
- On Windows: open an existing encrypted database, run a search, change the password

## Licenses

SQLCipher: [BSD-style](LICENSE-SQLCipher.txt) (Zetetic LLC).
LibTomCrypt 1.18.2: [dual WTFPL/public domain](LICENSE-LibTomCrypt.txt).
Both are GPLv3-compatible. This is SQLCipher Community Edition built unofficially;
it is not a Zetetic-supported binary.

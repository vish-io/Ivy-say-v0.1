# Signed automatic updates

Automatic updates are enabled only in the per-user installation at `%LOCALAPPDATA%\Programs\Ivy Say` when its build contains a pinned update public key. Ordinary development and CI artifact builds have no key and do not check for updates. Existing installations must first install an updater-enabled release manually.

The app checks the latest non-prerelease GitHub Release at startup and every three minutes while idle. It verifies signed metadata with its pinned P-256 public key, requires a newer version, downloads a bounded installer, and verifies its SHA-256 digest. Updates are staged under the user's temporary directory. They install only when Ivy has no active recording or processing, no recovery text or other visible Ivy window, and Windows reports a minute without user input; the app closes and restarts. This is not instantaneous: offline machines, GitHub rate limits, open windows, pending recovery, and active users delay updates. Failure to check or verify leaves the app running unchanged. An installation failure is reported in Settings and suppresses retries for 24 hours. Installer interruption or a failed in-place installation can still require a manual reinstall; rollback is not currently implemented. No dictation, Groq key, or personal words are sent to GitHub by the updater.

## Release setup

Before distributing the first updater-enabled build, generate an ECDSA P-256 key pair securely on a trusted machine. Configure the GitHub Actions repository variable `IVYSAY_UPDATE_PUBLIC_KEY` with the base64-encoded SubjectPublicKeyInfo (DER) public key and the GitHub Actions repository secret `IVYSAY_UPDATE_PRIVATE_KEY` with the base64-encoded PKCS#8 (DER) private key. Never commit the private key or paste it into chat. Store an encrypted offline backup and restrict repository and release permissions. Losing the private key prevents releases trusted by already-installed builds; key rotation is not yet implemented. Protect the Actions signing secret and release access. A compromised signing key allows attackers to authorize malicious updates.

After merging the release workflow to the default branch, create an intentional non-prerelease GitHub Release with a `vMAJOR.MINOR.PATCH` tag pointing to a tested commit. Each version component must be at most 65534 and releases must increase monotonically. The workflow checks the matching key pair, runs tests, embeds the public key and version, builds an Inno Setup installer, signs metadata, and attaches `IvySay-Setup-x64.exe`, `IvySay-update.json`, and `IvySay-update.sig`. GitHub will show the release before assets are ready; clients retry on their next check. GitHub Actions artifacts are not update releases.

The update signature does not provide Windows publisher identity. The installer is not Authenticode signed by this workflow; Windows SmartScreen may warn. A separate code-signing certificate and signing step are needed for Windows publisher identification. Review and test releases on real Windows machines before distribution, including install, active dictation, pending recovery, open settings, offline operation, corrupted or unsigned assets, interrupted installs, version upgrades, and restart. The signed metadata mechanism itself does not provide rollback, key rotation, or protection against a compromised signing key.

## Verified so far

- `v1.0.0` upgraded automatically to `v1.0.1` on a real Windows 11 machine after the idle wait, and Windows **Settings → Apps → Installed apps** reported `1.0.1` afterwards. The app closed and restarted without prompting.
- Defect found and fixed in the pipeline for `v1.0.7`: releases `v1.0.2`–`v1.0.6` were built from the release tag, and every one of those tags pointed at the same old commit, so five releases shipped identical pre-1.0.2 code while the version number advanced. The workflow now builds the default branch tip, asserts the checked-out commit equals the remote branch tip, stamps the commit into the assembly, and fails the release if the published files do not carry that stamp. `v1.0.7` was the first release built through these checks and it passed: it was built from `main` at `0bb80ab5`, the published assembly was re-read and confirmed to carry that commit, and the installer was confirmed to package it with version 1.0.7.
- Still unverified: updating while dictation is active, while Settings or another Ivy window is open, with pending recovery text, offline, or with corrupted or unsigned assets. Recovery from an interrupted installer and rollback also remain unimplemented.

## Manually checking and downloading

Settings → **Updates** shows the running version, the source build stamp, when the last check happened, and whether an update is ready. **Check for updates** runs a signed check immediately, ignoring the 24-hour failure back-off. **Download latest** appears only when a newer signed version exists; it downloads and verifies it, then installs as soon as Settings is closed and Ivy is idle.

## Checking the installed version

Windows **Settings → Apps → Installed apps → Ivy Say** shows the installed version for every release. Ivy's own Settings shows the running version from 1.0.1 onward and, from 1.0.7 onward, the short commit the build came from — so an installed copy can be matched against the commit a release was built from.

## Portable backup and restore

The setup script stores one encrypted local backup tied to your Windows account. Run `tools/Backup-IvySay-UpdateKey.ps1` in PowerShell 7 to export a portable `.ivykey` file protected by a passphrase you choose. The script verifies the new file decrypts before reporting success, and prints the public-key fingerprint so you can compare it with a record made earlier.

To recover on a fresh Windows profile, run the same script with `-Restore -Path <file>` before running setup again. A restore recreates only the local encrypted backup; the GitHub secret and variable must still exist. Never keep the passphrase next to the file. Losing both the portable file and the passphrase means future releases cannot be trusted by installed copies, and key rotation is not implemented.

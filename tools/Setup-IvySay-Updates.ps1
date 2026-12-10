# One-time setup for Ivy Say's update-signing key. Run on your own Windows PC.
# Never print, commit, or share the private key or its backup.
$ErrorActionPreference = 'Stop'
$repo = 'vish-io/Ivy-say-v0.1'
$secretName = 'IVYSAY_UPDATE_PRIVATE_KEY'
$variableName = 'IVYSAY_UPDATE_PUBLIC_KEY'
$folder = Join-Path $env:LOCALAPPDATA 'IvySay-Signing'
$backup = Join-Path $folder 'update-key.dpapi'
$key = $null
$privateBytes = $null
$plainBackup = $null
$exitCode = 0

try {
    if ($PSVersionTable.PSVersion.Major -lt 7 -or $env:OS -ne 'Windows_NT') {
        throw 'Run this script in PowerShell 7 on Windows.'
    }
    if (-not (Get-Command gh -ErrorAction SilentlyContinue)) {
        throw 'GitHub CLI is not installed. Install it from https://cli.github.com/ and try again.'
    }
    Add-Type -AssemblyName System.Security.Cryptography.ProtectedData
    if (Test-Path -LiteralPath $backup) {
        throw 'A local key backup already exists. Stop: do not replace it. Ask for recovery help.'
    }

    Write-Host 'Checking GitHub sign-in...'
    & gh auth status *> $null
    if ($LASTEXITCODE -ne 0) {
        Write-Host 'GitHub sign-in is required. Follow the prompts.'
        & gh auth login --hostname github.com --web
        if ($LASTEXITCODE -ne 0) { throw 'GitHub sign-in did not complete.' }
    }

    # Listing first lets us distinguish no key from lack of permission. A failed
    # permission check must never be treated as permission to replace a key.
    Write-Host 'Checking the repository for an existing signing key...'
    $secretNames = @(& gh api --paginate "repos/$repo/actions/secrets?per_page=100" --jq '.secrets[].name' 2>$null)
    if ($LASTEXITCODE -ne 0) { throw 'Cannot check repository Actions secrets. Sign in with a repository administrator account that can manage Actions secrets.' }
    $variableNames = @(& gh api --paginate "repos/$repo/actions/variables?per_page=100" --jq '.variables[].name' 2>$null)
    if ($LASTEXITCODE -ne 0) { throw 'Cannot check repository Actions variables. Sign in with a repository administrator account that can manage Actions variables.' }
    if ($secretNames -contains $secretName -or $variableNames -contains $variableName) {
        throw 'A signing key or variable already exists on GitHub. Stop: do not replace it. Ask for recovery help.'
    }
    $confirm = Read-Host "Set up a new update-signing key for $repo? Type YES to continue"
    if ($confirm -cne 'YES') { throw 'Setup cancelled; no key was created.' }

    # Curve lookup APIs differ between PowerShell and .NET builds; try each.
    $curve = $null
    foreach ($lookup in @(
            { $c = [System.Security.Cryptography.ECCurve]::CreateFromFriendlyName('nistP256'); if ($c.Oid.Value) { $c } },
            { $c = [System.Security.Cryptography.ECCurve]::CreateFromValue('1.2.840.10045.3.1.7'); if ($c.Oid.Value) { $c } },
            { $c = [System.Security.Cryptography.ECCurve]::NamedCurves.nistP256; if ($c.Oid.Value) { $c } })) {
        try { $curve = & $lookup } catch { $curve = $null }
        if ($curve) { break }
    }
    if ($curve) {
        $key = [System.Security.Cryptography.ECDsa]::Create($curve)
    }
    else {
        $key = [System.Security.Cryptography.ECDsa]::Create()
        if ($key.KeySize -ne 256) { throw 'This Windows/.NET version cannot create a P-256 update key. Nothing was changed.' }
    }
    if (-not $key -or $key.KeySize -ne 256) { throw 'Could not create a P-256 update key. Nothing was changed.' }
    $privateBytes = $key.ExportPkcs8PrivateKey()
    if (-not $privateBytes -or $privateBytes.Length -eq 0) { throw 'Could not export the update key. Nothing was changed.' }
    $private64 = [Convert]::ToBase64String($privateBytes)
    $public64 = [Convert]::ToBase64String($key.ExportSubjectPublicKeyInfo())

    # Save an encrypted recovery copy before making any GitHub changes. DPAPI
    # ties it to this Windows account; it is not a portable disaster backup.
    [void](New-Item -ItemType Directory -Force -Path $folder)
    $plainBackup = [Text.Encoding]::UTF8.GetBytes(($private64 + "`n" + $public64))
    $encrypted = [System.Security.Cryptography.ProtectedData]::Protect($plainBackup, $null, [System.Security.Cryptography.DataProtectionScope]::CurrentUser)
    $backupFile = [IO.File]::Open($backup, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
    try { $backupFile.Write($encrypted, 0, $encrypted.Length); $backupFile.Flush($true) } finally { $backupFile.Dispose() }

    Write-Host 'Saving the private key to GitHub Actions...'
    $private64 | & gh secret set $secretName --repo $repo
    if ($LASTEXITCODE -ne 0) { throw 'Private-key upload failed. Keep the backup; do not run setup again.' }

    Write-Host 'Saving the public key to GitHub Actions...'
    $json = @{ name = $variableName; value = $public64 } | ConvertTo-Json -Compress
    $json | & gh api --method POST "repos/$repo/actions/variables" --input - > $null
    if ($LASTEXITCODE -ne 0) { throw 'Public-key upload failed after the private key was saved. Keep the backup; do not run setup again.' }

    Write-Host ''
    Write-Host 'Key setup complete.' -ForegroundColor Green
    Write-Host "Encrypted local backup: $backup"
    Write-Host 'This backup is tied to this Windows account and may not survive a Windows reset.'
    Write-Host 'Do not share it. Ask for help making a secure, recoverable backup before distributing the app.'
    Write-Host 'Tell me: key setup done. The app is not released or tested by this script.'
}
catch {
    $exitCode = 1
    Write-Host "Setup stopped at line $($_.InvocationInfo.ScriptLineNumber): $($_.Exception.Message)" -ForegroundColor Red
    if (Test-Path -LiteralPath $backup) {
        Write-Host "Keep this encrypted backup and do not rerun setup: $backup"
    }
    Write-Host 'Share only the error message, never a key or login code.'
}
finally {
    if ($privateBytes) { [System.Security.Cryptography.CryptographicOperations]::ZeroMemory($privateBytes) }
    if ($plainBackup) { [System.Security.Cryptography.CryptographicOperations]::ZeroMemory($plainBackup) }
    $private64 = $null
    if ($key) { $key.Dispose() }
}
exit $exitCode

# Portable encrypted backup (and restore) for Ivy Say's update-signing key.
# The exported file is protected by a passphrase you choose. Store the passphrase
# separately from the file, for example in a password manager.
param(
    [switch]$Restore,
    [switch]$SelfTest,
    [string]$Path
)

$ErrorActionPreference = 'Stop'
$script:Magic = [Text.Encoding]::ASCII.GetBytes('IVYSAYKEY1')
$script:Iterations = 600000
$script:Folder = Join-Path $env:LOCALAPPDATA 'IvySay-Signing'
$script:DpapiPath = Join-Path $script:Folder 'update-key.dpapi'
$ExitCode = 0
$script:PlainKey = $null
$script:Passphrase = $null

function Read-SecretText([string]$Prompt) {
    $secure = Read-Host $Prompt -AsSecureString
    $ptr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try { return [Runtime.InteropServices.Marshal]::PtrToStringBSTR($ptr) }
    finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($ptr) }
}

function Get-DpapiKeyBytes([byte[]]$Wrapped) {
    [byte[]]$raw = $null
    try {
        $raw = [Security.Cryptography.ProtectedData]::Unprotect(
            $Wrapped, $null, [Security.Cryptography.DataProtectionScope]::CurrentUser)
        $text = [Text.Encoding]::UTF8.GetString($raw)
        return , ([Convert]::FromBase64String($text.Split("`n")[0]))
    }
    finally {
        if ($raw) { [Security.Cryptography.CryptographicOperations]::ZeroMemory($raw) }
    }
}

function Get-Fingerprint([byte[]]$Der) {
    $ec = [Security.Cryptography.ECDsa]::Create()
    try {
        $read = 0
        $ec.ImportPkcs8PrivateKey($Der, [ref]$read)
        if ($read -ne $Der.Length -or $ec.KeySize -ne 256) { throw 'Key is not a P-256 private key.' }
        [byte[]]$pub = $ec.ExportSubjectPublicKeyInfo()
        return [BitConverter]::ToString([Security.Cryptography.SHA256]::HashData($pub)).Replace('-', '')
    }
    finally { $ec.Dispose() }
}

function Derive-Key([string]$Pass, [byte[]]$Salt) {
    $kdf = [Security.Cryptography.Rfc2898DeriveBytes]::new(
        $Pass, $Salt, $script:Iterations, [Security.Cryptography.HashAlgorithmName]::SHA256)
    try { return , $kdf.GetBytes(32) } finally { $kdf.Dispose() }
}

# File layout: magic (10) | salt (16) | nonce (12) | tag (16) | ciphertext (>= 70)
function Protect-KeyFile([byte[]]$Der, [string]$Pass, [byte[]]$Salt = $null, [byte[]]$Nonce = $null) {
    if (-not $Salt) { $Salt = [Security.Cryptography.RandomNumberGenerator]::GetBytes(16) }
    if (-not $Nonce) { $Nonce = [Security.Cryptography.RandomNumberGenerator]::GetBytes(12) }
    $tag = [byte[]]::new(16)
    $derived = Derive-Key $Pass $Salt
    $cipher = [byte[]]::new($Der.Length)
    $aes = [Security.Cryptography.AesGcm]::new($derived)
    try { $aes.Encrypt($Nonce, $Der, $cipher, $tag, $script:Magic) }
    finally { $aes.Dispose(); [Security.Cryptography.CryptographicOperations]::ZeroMemory($derived) }
    $out = [byte[]]::new(54 + $cipher.Length)
    $script:Magic.CopyTo($out, 0)
    $Salt.CopyTo($out, 10)
    $Nonce.CopyTo($out, 26)
    $tag.CopyTo($out, 38)
    $cipher.CopyTo($out, 54)
    [Security.Cryptography.CryptographicOperations]::ZeroMemory($cipher)
    return , $out
}

function Unprotect-KeyFile([byte[]]$File, [string]$Pass) {
    if ($File.Length -lt 70 -or (($File[0..9] -join ',') -ne ($script:Magic -join ','))) {
        throw 'This is not an Ivy Say key backup file.'
    }
    $derived = Derive-Key $Pass ([byte[]]$File[10..25])
    $plain = [byte[]]::new($File.Length - 54)
    $aes = [Security.Cryptography.AesGcm]::new($derived)
    try {
        $aes.Decrypt([byte[]]$File[26..37], [byte[]]$File[54..($File.Length - 1)], [byte[]]$File[38..53], $plain, $script:Magic)
    }
    catch { throw 'Could not decrypt the backup. Check the passphrase; the file may be damaged.' }
    finally { $aes.Dispose(); [Security.Cryptography.CryptographicOperations]::ZeroMemory($derived) }
    return , $plain
}

function Invoke-Restore([string]$File) {
    if (-not (Test-Path -LiteralPath $File)) { throw 'The backup file was not found.' }
    if (Test-Path -LiteralPath $script:DpapiPath) { throw 'A local key backup already exists. Stop: do not overwrite it.' }
    $pass = Read-SecretText 'Backup passphrase'
    $script:PlainKey = Unprotect-KeyFile ([IO.File]::ReadAllBytes($File)) $pass
    $pass = $null
    $fingerprint = Get-Fingerprint $script:PlainKey

    $ec = [Security.Cryptography.ECDsa]::Create()
    try {
        $read = 0
        $ec.ImportPkcs8PrivateKey($script:PlainKey, [ref]$read)
        $public = [Convert]::ToBase64String($ec.ExportSubjectPublicKeyInfo())
    }
    finally { $ec.Dispose() }
    $text = [Convert]::ToBase64String($script:PlainKey) + "`n" + $public
    [byte[]]$utf8 = [Text.Encoding]::UTF8.GetBytes($text)
    try {
        $wrapped = [Security.Cryptography.ProtectedData]::Protect(
            $utf8, $null, [Security.Cryptography.DataProtectionScope]::CurrentUser)
    }
    finally { [Security.Cryptography.CryptographicOperations]::ZeroMemory($utf8) }
    [void](New-Item -ItemType Directory -Force -Path $script:Folder)
    [IO.File]::WriteAllBytes($script:DpapiPath, $wrapped)

    Write-Host ''
    Write-Host 'Restored the local key backup.' -ForegroundColor Green
    Write-Host "Public-key fingerprint: $fingerprint"
    Write-Host 'Compare this fingerprint with your earlier record before publishing a release.'
    Write-Host 'A restore does not change the GitHub secret or variable.'
}

function Invoke-Backup([string]$OutFile) {
    if (-not (Test-Path -LiteralPath $script:DpapiPath)) { throw 'No local key backup found. Run the setup script first.' }
    if (Test-Path -LiteralPath $OutFile) { throw 'That file already exists. Choose another path.' }
    $privateKey = Get-DpapiKeyBytes ([IO.File]::ReadAllBytes($script:DpapiPath))
    try {
        $fingerprint = Get-Fingerprint $privateKey
        $first = Read-SecretText 'Choose a strong backup passphrase (at least 12 characters)'
        $second = Read-SecretText 'Repeat the passphrase'
        if ($first -cne $second) { throw 'The passphrases do not match.' }
        if ($first.Length -lt 12) { throw 'Use at least 12 characters.' }
        $script:Passphrase = $first

        $bytes = Protect-KeyFile $privateKey $script:Passphrase
        $stream = [IO.File]::Open($OutFile, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
        try { $stream.Write($bytes, 0, $bytes.Length); $stream.Flush($true) }
        finally { $stream.Dispose() }
        [Security.Cryptography.CryptographicOperations]::ZeroMemory($bytes)

        # Prove the new file decrypts before declaring success.
        $verify = Unprotect-KeyFile ([IO.File]::ReadAllBytes($OutFile)) $script:Passphrase
        $verifiedFingerprint = Get-Fingerprint $verify
        [Security.Cryptography.CryptographicOperations]::ZeroMemory($verify)
        if ($verifiedFingerprint -ne $fingerprint) { throw 'Backup verification failed. Do not delete anything.' }

        Write-Host ''
        Write-Host 'Portable encrypted backup created and verified.' -ForegroundColor Green
        Write-Host "File: $OutFile"
        Write-Host "Public-key fingerprint: $fingerprint"
        Write-Host ''
        Write-Host 'Copy the file somewhere durable, such as an offline USB drive,' -ForegroundColor Yellow
        Write-Host 'and keep the passphrase in a password manager, not next to the file.'
    }
    finally { if ($privateKey) { [Security.Cryptography.CryptographicOperations]::ZeroMemory($privateKey) } }
}

function Invoke-SelfTest {
    $ec = [Security.Cryptography.ECDsa]::Create([Security.Cryptography.ECCurve]::CreateFromFriendlyName('nistP256'))
    try { $der = $ec.ExportPkcs8PrivateKey() } finally { $ec.Dispose() }
    $fingerprint = Get-Fingerprint $der
    $file = Protect-KeyFile $der 'self-test-passphrase'

    if ($file.Length -le 70) { throw 'Self-test: output file is too small.' }
    $restored = Unprotect-KeyFile $file 'self-test-passphrase'
    if ((Get-Fingerprint $restored) -ne $fingerprint) { throw 'Self-test: round trip changed the key.' }
    [Security.Cryptography.CryptographicOperations]::ZeroMemory($restored)

    $tampered = [byte[]]$file.Clone()
    $tampered[60] = $tampered[60] -bxor 1
    $rejected = $false
    try { [void](Unprotect-KeyFile $tampered 'self-test-passphrase') } catch { $rejected = $true }
    if (-not $rejected) { throw 'Self-test: modified file was accepted.' }

    $rejected = $false
    try { [void](Unprotect-KeyFile $file 'wrong-passphrase-value') } catch { $rejected = $true }
    if (-not $rejected) { throw 'Self-test: wrong passphrase was accepted.' }

    $rejected = $false
    try { [void](Unprotect-KeyFile ([byte[]](1..80)) 'self-test-passphrase') } catch { $rejected = $true }
    if (-not $rejected) { throw 'Self-test: non-backup input was accepted.' }

    Write-Host 'Backup self-test passed.'
}

try {
    if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'Run this in PowerShell 7.' }
    if ($SelfTest) {
        Invoke-SelfTest
    }
    elseif ($env:OS -ne 'Windows_NT') {
        throw 'Run this on Windows.'
    }
    else {
        Add-Type -AssemblyName System.Security.Cryptography.ProtectedData
        if ($Restore) {
            if (-not $Path) { throw 'Pass the .ivykey file with -Path.' }
            Invoke-Restore $Path
        }
        else {
            if (-not $Path) {
                $Path = Join-Path $HOME ('IvySay-Update-Key-{0}.ivykey' -f (Get-Date -Format 'yyyyMMdd-HHmmss'))
            }
            Invoke-Backup $Path
        }
    }
}
catch {
    $ExitCode = 1
    Write-Host "Stopped: $($_.Exception.Message)" -ForegroundColor Red
    Write-Host 'Share only this message, never the passphrase or key.'
}
finally {
    if ($script:PlainKey) { [Security.Cryptography.CryptographicOperations]::ZeroMemory($script:PlainKey) }
    $script:Passphrase = $null
}
exit $ExitCode

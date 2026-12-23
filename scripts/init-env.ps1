$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
if (Test-Path .env) { Write-Output 'Keeping existing .env'; exit 0 }
function New-DatabasePassword {
    $bytes = New-Object byte[] 32
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
    [BitConverter]::ToString($bytes).Replace('-', '')
}
Get-Content .env.example | ForEach-Object {
    if ($_ -in 'MYSQL_PASSWORD=', 'MYSQL_ROOT_PASSWORD=') { $_ + (New-DatabasePassword) } else { $_ }
} | Set-Content -Encoding Ascii .env
Write-Output 'Created local .env'

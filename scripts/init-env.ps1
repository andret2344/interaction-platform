$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '..'
$file = Join-Path $root '.env'
if (Test-Path -LiteralPath $file) { Write-Output 'Keeping existing .env'; return }

function New-DatabasePassword {
    $bytes = New-Object byte[] 32
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
    [BitConverter]::ToString($bytes).Replace('-', '')
}

$lines = Get-Content -LiteralPath (Join-Path $root '.env.example') | ForEach-Object {
    if ($_ -in 'MYSQL_PASSWORD=', 'MYSQL_ROOT_PASSWORD=') { $_ + (New-DatabasePassword) } else { $_ }
}
# LF keeps the same checkout usable from WSL. CreateNew refuses to replace a concurrent initializer.
$contents = [Text.Encoding]::ASCII.GetBytes(($lines -join [char]10) + [char]10)
$stream = [IO.File]::Open($file, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
try { $stream.Write($contents, 0, $contents.Length) } finally { $stream.Dispose() }
Write-Output 'Created local .env'

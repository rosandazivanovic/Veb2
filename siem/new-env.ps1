<#
  Pravi siem\.env sa nasumičnim lozinkama za Elastic Stack (pokreni jednom, iz foldera siem):
      .\new-env.ps1
  Fajl .env nije u gitu. Postojeći .env se ne dira; za nove lozinke obriši ga i pokreni ponovo
  (tada i: docker compose down, pa docker compose up -d, da es-setup postavi nove lozinke).
#>
$envFile = Join-Path $PSScriptRoot ".env"
if (Test-Path $envFile) {
    Write-Host ".env već postoji, ništa nije promijenjeno: $envFile" -ForegroundColor Yellow
    exit 0
}

function New-Secret([int]$length) {
    $chars = [char[]]'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789'
    $bytes = New-Object byte[] $length
    [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    -join ($bytes | ForEach-Object { $chars[$_ % $chars.Length] })
}

$lines = @(
    "# Lozinke za lokalni Elastic Stack (napravljeno skriptom new-env.ps1). NE dodavati u git.",
    "ELASTIC_PASSWORD=$(New-Secret 20)",
    "KIBANA_SYSTEM_PASSWORD=$(New-Secret 20)",
    "KIBANA_ENCRYPTION_KEY=$(New-Secret 40)",
    "FILEBEAT_PASSWORD=$(New-Secret 20)",
    "TP_DETECTOR_PASSWORD=$(New-Secret 20)",
    "TP_ANALYST_PASSWORD=$(New-Secret 20)"
)
# ASCII bez BOM-a, da ga Docker Compose ispravno pročita
[System.IO.File]::WriteAllLines($envFile, $lines, (New-Object System.Text.ASCIIEncoding))
Write-Host "Napravljen $envFile" -ForegroundColor Green
Write-Host "Prijava u Kibanu: korisnik elastic (administrator) ili tp_analyst (samo čitanje); lozinke su u tom fajlu."

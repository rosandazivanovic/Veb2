<#
  Simulacija napada na lokalno pokrenutu aplikaciju, da se pokaže da SIEM pravila detektuju prijetnje.
  Sve ide kroz API Gateway (zadano http://localhost:5000). Koristi samo svoju lokalnu instalaciju.

  Primjeri (iz foldera siem/detections):
      .\simulate-attacks.ps1 -Scenario BruteForce -Email "ana@example.com"
      .\simulate-attacks.ps1 -Scenario Spraying
      .\simulate-attacks.ps1 -Scenario ShareGuess
      .\simulate-attacks.ps1 -Scenario BadToken
      .\simulate-attacks.ps1 -Scenario MassPdf -Email "ana@example.com" -Password "TvojaLozinka" -PlanId 11
      .\simulate-attacks.ps1 -Scenario All -Email "ana@example.com" -Password "TvojaLozinka" -PlanId 11

  Nakon toga pokreni .\run-detections.ps1 (Filebeat treba nekoliko sekundi da pošalje događaje).
#>
param(
    [ValidateSet("BruteForce", "Spraying", "ShareGuess", "BadToken", "MassPdf", "All")]
    [string]$Scenario = "All",
    [string]$Gateway = "http://localhost:5000",
    [string]$Email = "napad-test@example.com",
    [string]$Password,
    [int]$PlanId
)

function Send($method, $path, $body, $headers) {
    try {
        $p = @{ Method = $method; Uri = "$Gateway$path"; UseBasicParsing = $true; Headers = $headers }
        if ($body) { $p.Body = ($body | ConvertTo-Json); $p.ContentType = "application/json" }
        return (Invoke-WebRequest @p).StatusCode
    } catch {
        if ($_.Exception.Response) { return [int]$_.Exception.Response.StatusCode }
        return "greška: $($_.Exception.Message)"
    }
}

function Brute-Force {
    Write-Host "`n== Brute force: 8 pogrešnih lozinki za $Email =="
    1..8 | ForEach-Object {
        $code = Send "POST" "/api/auth/login" @{ email = $Email; password = "pogresno$_" } @{}
        Write-Host ("  pokušaj {0}: HTTP {1}" -f $_, $code)
    }
    Write-Host "  (očekivano: 401 pet puta, zatim 429 jer je nalog zaključan)"
}

function Spraying {
    Write-Host "`n== Password spraying: ista lozinka na 12 različitih naloga =="
    1..12 | ForEach-Object {
        $code = Send "POST" "/api/auth/login" @{ email = "korisnik$_@example.com"; password = "Lozinka123!" } @{}
        Write-Host ("  nalog {0}: HTTP {1}" -f $_, $code)
    }
}

function Share-Guess {
    Write-Host "`n== Pogađanje tokena dijeljenih linkova: 10 nasumičnih tokena =="
    1..10 | ForEach-Object {
        $token = [guid]::NewGuid().ToString("N")
        $code = Send "GET" "/api/shared-plans/$token" $null @{}
        Write-Host ("  token {0}...: HTTP {1}" -f $token.Substring(0, 8), $code)
    }
}

function Bad-Token {
    Write-Host "`n== Zahtjevi sa nevažećim tokenom: 6 puta =="
    1..6 | ForEach-Object {
        $code = Send "GET" "/api/travel-plans" $null @{ Authorization = "Bearer nevazeci.token.vrijednost" }
        Write-Host ("  zahtjev {0}: HTTP {1}" -f $_, $code)
    }
}

function Mass-Pdf {
    if (-not $Password -or -not $PlanId) { Write-Host "`nMassPdf traži -Password i -PlanId." -ForegroundColor Yellow; return }
    Write-Host "`n== Masovni izvoz PDF-a: 8 puta za plan $PlanId =="
    try {
        $login = Invoke-RestMethod -Method Post -Uri "$Gateway/api/auth/login" -ContentType "application/json" `
            -Body (@{ email = $Email; password = $Password } | ConvertTo-Json)
    } catch { Write-Host "  prijava nije uspjela: $($_.Exception.Message)" -ForegroundColor Red; return }
    1..8 | ForEach-Object {
        $code = Send "GET" "/api/travel-plans/$PlanId/pdf" $null @{ Authorization = "Bearer $($login.token)" }
        Write-Host ("  izvoz {0}: HTTP {1}" -f $_, $code)
    }
}

switch ($Scenario) {
    "BruteForce" { Brute-Force }
    "Spraying"   { Spraying }
    "ShareGuess" { Share-Guess }
    "BadToken"   { Bad-Token }
    "MassPdf"    { Mass-Pdf }
    "All"        { Brute-Force; Spraying; Share-Guess; Bad-Token; Mass-Pdf }
}
Write-Host "`nGotovo. Pričekaj 10-ak sekundi pa pokreni .\run-detections.ps1"

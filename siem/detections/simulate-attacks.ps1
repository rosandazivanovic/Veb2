<#
  Simulacija napada na lokalno pokrenutu aplikaciju, da se pokaže da SIEM pravila detektuju prijetnje.
  Zahtjevi idu kroz API Gateway (zadano http://localhost:5000), osim scenarija InternalBypass koji namjerno
  zaobilazi gateway. Koristi samo na svojoj lokalnoj instalaciji.

  Scenariji i pravila koja treba da okinu:
      MassPdf         R5   8 izvoza istog plana u PDF                          (-Email -Password -PlanId)
      Forbidden       R6   6 pokušaja čitanja tuđeg plana                      (-Email -Password -ForeignPlanId)
      RoleChange      R9   admin dodjeljuje ulogu admin, pa je vraća na user    (-AdminEmail -AdminPassword -TargetUserId)
      ShareGuess      R4   10 nasumičnih tokena na /api/shared-plans
      ShareGuessApi   R4   6 nasumičnih tokena kroz X-Shared-Token na troškove  (-PlanId)
      BadToken        R7   6 zahtjeva sa nevažećim JWT-om na listu planova
      BadTokenExpense R7   6 zahtjeva sa nevažećim JWT-om na troškove (ranije nevidljivo)  (-PlanId)
      InternalProbe   R10  pozivi internih endpointa kroz gateway (blokirani)
      InternalBypass  R8   direktan poziv servisa mimo gateway-a, pogrešna interna tajna
      Spraying        R2   ista lozinka na 12 naloga
      BruteForce      R1, R3  8 pogrešnih lozinki redom
      ParallelBrute   R1, R3  20 pogrešnih lozinki ISTOVREMENO (najviše 5 smije doći do provjere lozinke)
      SuccessAfterFail R13 3 pogrešne lozinke za -Email, pa ispravna (kao da je napadač pogodio lozinku)  (-Email -Password)
      RateLimit       R15, R2 40 prijava zaredom sa iste IP; gateway propušta 30 u minuti, ostale odbija sa 429

  U scenariju All prije ParallelBrute i RateLimit skripta čeka po 61 s, da ograničenje gateway-a (30 prijava u minuti
  po IP adresi) ne pomiješa rezultate scenarija.

  R12 (servis ne šalje heartbeat) i R14 (neobrađena greška) se ne simuliraju skriptom: za R12 zaustavi Filebeat
  ili servis na 5+ minuta, za R14 zaustavi SQL Server servis i otvori listu planova (vidi docs/detection-rules.md).

  All pokreće sve scenarije za koje su dati parametri. Prvo idu MassPdf, Forbidden i RoleChange (trebaju
  ispravnu prijavu), a na kraju napadi koji zaključavaju nalog. BruteForce i ParallelBrute koriste
  -AttackEmail (zadano napad-test@example.com), da ne zaključaju nalog iz -Email.

  Primjer:
      .\simulate-attacks.ps1 -Scenario All -Email "jelena.maric@example.com" -Password "Demo1234!" -PlanId 13 `
          -ForeignPlanId 5 -AdminEmail "admin@example.com" -AdminPassword "..." -TargetUserId 8
  Nakon toga pokreni .\run-detections.ps1 (Filebeat treba nekoliko sekundi da pošalje događaje).
#>
param(
    [ValidateSet("All", "MassPdf", "Forbidden", "RoleChange", "ShareGuess", "ShareGuessApi", "BadToken",
                 "BadTokenExpense", "InternalProbe", "InternalBypass", "Spraying", "BruteForce", "ParallelBrute",
                 "SuccessAfterFail", "RateLimit")]
    [string]$Scenario = "All",
    [string]$Gateway = "http://localhost:5000",
    [string]$ReverseProxy = "http://localhost:19081/TravelPlannerApp",
    [string]$Email,
    [string]$Password,
    [int]$PlanId,
    [int]$ForeignPlanId,
    [string]$AttackEmail = "napad-test@example.com",
    [string]$AdminEmail,
    [string]$AdminPassword,
    [int]$TargetUserId
)

[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

function Send($method, $url, $body, $headers) {
    try {
        $p = @{ Method = $method; Uri = $url; UseBasicParsing = $true; Headers = $headers }
        if ($body) { $p.Body = [System.Text.Encoding]::UTF8.GetBytes(($body | ConvertTo-Json)); $p.ContentType = "application/json; charset=utf-8" }
        return (Invoke-WebRequest @p).StatusCode
    } catch {
        if ($_.Exception.Response) { return [int]$_.Exception.Response.StatusCode }
        return "greška: $($_.Exception.Message)"
    }
}

function Get-Token($email, $password) {
    try {
        $body = [System.Text.Encoding]::UTF8.GetBytes((@{ email = $email; password = $password } | ConvertTo-Json))
        $r = Invoke-RestMethod -Method Post -Uri "$Gateway/api/auth/login" -ContentType "application/json; charset=utf-8" -Body $body
        return $r.token
    } catch {
        Write-Host "  prijava za $email nije uspjela: $($_.Exception.Message)" -ForegroundColor Red
        return $null
    }
}

function Skip($name, $needs) { Write-Host "`n== $name preskočen: potrebno $needs ==" -ForegroundColor Yellow }

function Mass-Pdf {
    if (-not $Email -or -not $Password -or -not $PlanId) { Skip "MassPdf" "-Email -Password -PlanId"; return }
    Write-Host "`n== Masovni izvoz PDF-a: 8 puta za plan $PlanId (R5) =="
    $token = Get-Token $Email $Password; if (-not $token) { return }
    1..8 | ForEach-Object {
        $code = Send "GET" "$Gateway/api/travel-plans/$PlanId/pdf" $null @{ Authorization = "Bearer $token" }
        Write-Host ("  izvoz {0}: HTTP {1}" -f $_, $code)
    }
}

function Forbidden {
    if (-not $Email -or -not $Password -or -not $ForeignPlanId) { Skip "Forbidden" "-Email -Password -ForeignPlanId (plan drugog korisnika)"; return }
    Write-Host "`n== Pristup tuđem planu ${ForeignPlanId}: 6 pokušaja (R6) =="
    $token = Get-Token $Email $Password; if (-not $token) { return }
    $h = @{ Authorization = "Bearer $token" }
    $paths = @("", "/destinations", "/activities", "/expenses", "/checklist", "/pdf")
    foreach ($p in $paths) {
        $code = Send "GET" "$Gateway/api/travel-plans/$ForeignPlanId$p" $null $h
        Write-Host ("  /api/travel-plans/{0}{1}: HTTP {2}" -f $ForeignPlanId, $p, $code)
    }
    Write-Host "  (očekivano: 404 za plan i PDF, 403 za destinacije, aktivnosti, troškove i listu)"
}

function Role-Change {
    if (-not $AdminEmail -or -not $AdminPassword -or -not $TargetUserId) { Skip "RoleChange" "-AdminEmail -AdminPassword -TargetUserId"; return }
    Write-Host "`n== Promjena uloge korisnika $TargetUserId u admin i nazad (R9) =="
    $token = Get-Token $AdminEmail $AdminPassword; if (-not $token) { return }
    $h = @{ Authorization = "Bearer $token" }
    Write-Host ("  uloga admin: HTTP {0}" -f (Send "PUT" "$Gateway/api/users/$TargetUserId/role" @{ role = "admin" } $h))
    Write-Host ("  uloga user:  HTTP {0}" -f (Send "PUT" "$Gateway/api/users/$TargetUserId/role" @{ role = "user" } $h))
}

function Share-Guess {
    Write-Host "`n== Pogađanje tokena dijeljenih linkova: 10 nasumičnih tokena (R4) =="
    1..10 | ForEach-Object {
        $token = [guid]::NewGuid().ToString("N")
        $code = Send "GET" "$Gateway/api/shared-plans/$token" $null @{}
        Write-Host ("  token {0}...: HTTP {1}" -f $token.Substring(0, 8), $code)
    }
}

function Share-Guess-Api {
    $plan = if ($PlanId) { $PlanId } else { 1 }
    Write-Host "`n== Pogađanje tokena kroz X-Shared-Token na troškove plana ${plan}: 6 puta (R4) =="
    1..6 | ForEach-Object {
        $token = [guid]::NewGuid().ToString()
        $code = Send "GET" "$Gateway/api/travel-plans/$plan/expenses" $null @{ "X-Shared-Token" = $token }
        Write-Host ("  token {0}...: HTTP {1}" -f $token.Substring(0, 8), $code)
    }
    Write-Host "  (očekivano: 401)"
}

function Bad-Token {
    Write-Host "`n== Zahtjevi sa nevažećim tokenom na listu planova: 6 puta (R7) =="
    1..6 | ForEach-Object {
        $code = Send "GET" "$Gateway/api/travel-plans" $null @{ Authorization = "Bearer nevazeci.token.vrijednost" }
        Write-Host ("  zahtjev {0}: HTTP {1}" -f $_, $code)
    }
}

function Bad-Token-Expense {
    $plan = if ($PlanId) { $PlanId } else { 1 }
    Write-Host "`n== Zahtjevi sa nevažećim tokenom na troškove plana ${plan}: 6 puta (R7) =="
    1..6 | ForEach-Object {
        $code = Send "GET" "$Gateway/api/travel-plans/$plan/expenses" $null @{ Authorization = "Bearer nevazeci.token.vrijednost" }
        Write-Host ("  zahtjev {0}: HTTP {1}" -f $_, $code)
    }
    Write-Host "  (očekivano: 401; prije ispravke 403 bez korisnika, pa ga nijedno pravilo nije brojalo)"
}

function Internal-Probe {
    Write-Host "`n== Pozivi internih endpointa kroz gateway (R10) =="
    $calls = @(
        @("GET",    "/api/travel-plans/1/access-check"),
        @("DELETE", "/api/travel-plans/internal/by-user/999999"),
        @("GET",    "/api/travel-plans/1/expenses/total"),
        @("DELETE", "/api/travel-plans/999999/checklist")
    )
    foreach ($c in $calls) {
        $code = Send $c[0] "$Gateway$($c[1])" $null @{ "X-Internal-Secret" = "pogresno" }
        Write-Host ("  {0} {1}: HTTP {2}" -f $c[0], $c[1], $code)
    }
    Write-Host "  (očekivano: 404, gateway ih ne prosljeđuje)"
}

function Internal-Bypass {
    Write-Host "`n== Direktan poziv servisa mimo gateway-a sa pogrešnom internom tajnom (R8) =="
    $url = "$ReverseProxy/ExpenseService/api/travel-plans/999999/expenses/total"
    $code = Send "GET" $url $null @{ "X-Internal-Secret" = "pogresno" }
    Write-Host ("  GET {0}: HTTP {1}" -f $url, $code)
    Write-Host "  (očekivano: 401)"
}

function Spraying {
    Write-Host "`n== Password spraying: ista lozinka na 12 različitih naloga (R2) =="
    1..12 | ForEach-Object {
        $code = Send "POST" "$Gateway/api/auth/login" @{ email = "korisnik$_@example.com"; password = "Lozinka123!" } @{}
        Write-Host ("  nalog {0}: HTTP {1}" -f $_, $code)
    }
}

function Brute-Force {
    Write-Host "`n== Brute force: 8 pogrešnih lozinki redom za $AttackEmail (R1, R3) =="
    1..8 | ForEach-Object {
        $code = Send "POST" "$Gateway/api/auth/login" @{ email = $AttackEmail; password = "pogresno$_" } @{}
        Write-Host ("  pokušaj {0}: HTTP {1}" -f $_, $code)
    }
    Write-Host "  (očekivano: 401 pet puta, zatim 429 jer je nalog zaključan)"
}

function Parallel-Brute {
    $target = "paralelno-" + $AttackEmail
    Write-Host "`n== Brute force: 20 pogrešnih lozinki ISTOVREMENO za $target (R1, R3) =="
    Add-Type -AssemblyName System.Net.Http
    # Windows PowerShell 5.1 inače otvara najviše 2 veze prema istom serveru, pa zahtjevi ne bi bili istovremeni.
    [System.Net.ServicePointManager]::DefaultConnectionLimit = 50
    $client = New-Object System.Net.Http.HttpClient
    $tasks = @()
    1..20 | ForEach-Object {
        $json = (@{ email = $target; password = "paralelno$_" } | ConvertTo-Json)
        $content = New-Object System.Net.Http.StringContent($json, [System.Text.Encoding]::UTF8, "application/json")
        $tasks += $client.PostAsync("$Gateway/api/auth/login", $content)
    }
    try { [System.Threading.Tasks.Task]::WaitAll([System.Threading.Tasks.Task[]]$tasks) } catch { }
    $codes = $tasks | ForEach-Object { if ($_.Status -eq "RanToCompletion") { [int]$_.Result.StatusCode } else { "greška" } }
    $codes | Group-Object | Sort-Object Name | ForEach-Object { Write-Host ("  HTTP {0}: {1} puta" -f $_.Name, $_.Count) }
    $client.Dispose()
    Write-Host "  (očekivano: najviše 5 puta 401, ostalo 429; prije ispravke svih 20 je moglo dobiti 401)"
}

function Success-After-Fail {
    if (-not $Email -or -not $Password) { Skip "SuccessAfterFail" "-Email -Password"; return }
    Write-Host "`n== Uspješna prijava nakon 3 neuspjele za $Email (R13) =="
    1..3 | ForEach-Object {
        $code = Send "POST" "$Gateway/api/auth/login" @{ email = $Email; password = "pogresno$_" } @{}
        Write-Host ("  pogrešna lozinka {0}: HTTP {1}" -f $_, $code)
    }
    $code = Send "POST" "$Gateway/api/auth/login" @{ email = $Email; password = $Password } @{}
    Write-Host ("  ispravna lozinka: HTTP {0}" -f $code)
    Write-Host "  (očekivano: 401, 401, 401, pa 200; nalog se ne zaključava jer je granica 5)"
}

function Rate-Limit {
    Write-Host "`n== Ograničenje broja zahtjeva: 40 prijava zaredom (R15) =="
    $codes = 1..40 | ForEach-Object {
        Send "POST" "$Gateway/api/auth/login" @{ email = "limit$_@example.com"; password = "pogresno" } @{}
    }
    $codes | Group-Object | Sort-Object Name | ForEach-Object { Write-Host ("  HTTP {0}: {1}x" -f $_.Name, $_.Count) }
    Write-Host "  (očekivano: do 30x 401, ostalo 429 sa gateway-a; ako su prije toga bile prijave u istoj minuti, 429 dolazi ranije)"
}

function Pause-RateLimit {
    Write-Host "`n   ... čekam 61 s da se resetuje ograničenje prijava na gateway-u ..." -ForegroundColor DarkGray
    Start-Sleep -Seconds 61
}

switch ($Scenario) {
    "MassPdf"         { Mass-Pdf }
    "Forbidden"       { Forbidden }
    "RoleChange"      { Role-Change }
    "ShareGuess"      { Share-Guess }
    "ShareGuessApi"   { Share-Guess-Api }
    "BadToken"        { Bad-Token }
    "BadTokenExpense" { Bad-Token-Expense }
    "InternalProbe"   { Internal-Probe }
    "InternalBypass"  { Internal-Bypass }
    "Spraying"        { Spraying }
    "BruteForce"      { Brute-Force }
    "ParallelBrute"   { Parallel-Brute }
    "SuccessAfterFail" { Success-After-Fail }
    "RateLimit"       { Rate-Limit }
    "All" {
        Mass-Pdf; Forbidden; Role-Change; Success-After-Fail
        Share-Guess; Share-Guess-Api; Bad-Token; Bad-Token-Expense
        Internal-Probe; Internal-Bypass
        Spraying; Brute-Force
        Pause-RateLimit; Parallel-Brute
        Pause-RateLimit; Rate-Limit
    }
}
Write-Host "`nGotovo. Pričekaj 10-ak sekundi pa pokreni .\run-detections.ps1"

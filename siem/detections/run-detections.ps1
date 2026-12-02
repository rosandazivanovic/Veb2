<#
  Pravila detekcije za Travel Planner. Upituje Elasticsearch (audit događaji) i ispisuje koja su pravila "okinula".
  Pokretanje (iz foldera siem/detections):
      .\run-detections.ps1                 # zadnjih 15 minuta
      .\run-detections.ps1 -Minutes 60
  Isti upiti su opisani u docs/detection-rules.md kao KQL, za ručno pokretanje u Kibani (Discover).
#>
param(
    [string]$Es = "http://localhost:9200",
    [int]$Minutes = 15
)

$index = "travelplanner-audit-*"

function Invoke-Rule {
    param(
        [string]$Id, [string]$Name, [string]$Severity, [string]$Mitre,
        [string]$Action, [string]$Outcome, [string]$GroupBy, [int]$Threshold
    )

    $filters = @(@{ range = @{ '@timestamp' = @{ gte = "now-${Minutes}m" } } },
                 @{ term  = @{ AuditAction = $Action } })
    if ($Outcome) { $filters += @{ term = @{ AuditOutcome = $Outcome } } }

    $body = @{
        size  = 0
        query = @{ bool = @{ filter = $filters } }
        aggs  = @{ g = @{ terms = @{ field = $GroupBy; min_doc_count = $Threshold; size = 20 } } }
    } | ConvertTo-Json -Depth 10

    try {
        $r = Invoke-RestMethod -Method Post -Uri "$Es/$index/_search" -ContentType "application/json" -Body $body
    } catch {
        Write-Host "[$Id] $Name : GREŠKA pri upitu ($($_.Exception.Message))" -ForegroundColor Red
        return 0
    }

    $hits = @($r.aggregations.g.buckets)
    if ($hits.Count -eq 0) {
        Write-Host "[ OK ] $Id  $Name" -ForegroundColor DarkGray
        return 0
    }
    $color = if ($Severity -eq "VISOKA") { "Red" } else { "Yellow" }
    Write-Host "[ALERT] $Id  $Name  (ozbiljnost: $Severity; MITRE: $Mitre)" -ForegroundColor $color
    foreach ($b in $hits) {
        Write-Host ("        {0} = {1}  ->  {2} događaja u {3} min" -f $GroupBy, $b.key, $b.doc_count, $Minutes) -ForegroundColor $color
    }
    return $hits.Count
}

Write-Host "Provjera pravila detekcije, zadnjih $Minutes min ($Es)`n"
$total = 0
$total += Invoke-Rule "R1" "Brute force: mnogo neuspjelih prijava na isti nalog"      "VISOKA"  "T1110.001"       "auth.login"              "failure" "Subject"   5
$total += Invoke-Rule "R2" "Password spraying: mnogo neuspjelih prijava sa jedne IP"   "VISOKA"  "T1110.003"       "auth.login"              "failure" "ClientIp"  10
$total += Invoke-Rule "R3" "Nalog zaključan zbog neuspjelih prijava"                   "SREDNJA" "T1110"           "auth.lockout"            $null     "Subject"   1
$total += Invoke-Rule "R4" "Pogađanje tokena dijeljenih linkova"                       "VISOKA"  "T1110"           "share.access"            "failure" "ClientIp"  5
$total += Invoke-Rule "R5" "Masovni izvoz PDF-a od jednog korisnika"                   "SREDNJA" "TA0010 Exfiltr." "plan.export_pdf"         "success" "UserId"    5
$total += Invoke-Rule "R6" "Ponovljeno odbijanje pristupa (403) za istog korisnika"    "SREDNJA" "TA0007 Discovery" "access.forbidden"       $null     "UserId"    5
$total += Invoke-Rule "R7" "Ponovljeni zahtjevi bez važeće prijave (401)"              "SREDNJA" "T1078"           "access.unauthorized"     $null     "ClientIp"  5
$total += Invoke-Rule "R8" "Pogrešna interna tajna (zaobilaženje gateway-a)"           "VISOKA"  "T1190"           "internal.secret_failure" $null     "Service"   1
$total += Invoke-Rule "R9" "Promjena uloge korisnika (eskalacija privilegija)"         "VISOKA"  "T1098"           "user.role_change"        $null     "Subject"   1

Write-Host ""
if ($total -gt 0) { Write-Host "Ukupno aktivnih alarma: $total" -ForegroundColor Red }
else { Write-Host "Nema aktivnih alarma." -ForegroundColor Green }

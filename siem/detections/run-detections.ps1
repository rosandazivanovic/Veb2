<#
  Pravila detekcije za Travel Planner. Upituje Elasticsearch (audit događaji), ispisuje koja su pravila
  "okinula" i nove alarme upisuje u indeks travelplanner-alerts-<datum> (vidljivi u Kibani).

  Pokretanje (iz foldera siem/detections):
      .\run-detections.ps1                      # jednom, zadnjih 15 minuta
      .\run-detections.ps1 -Minutes 60
      .\run-detections.ps1 -Loop                # stalno, provjera svakih 60 s (zaustavljanje: Ctrl+C)
      .\run-detections.ps1 -Loop -IntervalSeconds 10
      .\run-detections.ps1 -NoStore             # samo ispis, bez upisa alarma

  Isti alarm se ne upisuje dvaput: novi zapis nastaje tek kada se za isto pravilo i istu grupu
  (npr. isti email ili IP) pojavi događaj noviji od posljednjeg događaja u zadnjem upisanom alarmu.
  (Poređenje po broju događaja nije dovoljno: kad stari događaji izađu iz prozora od N minuta,
  novi napad može dati isti broj kao raniji alarm i ostati neprijavljen.)
  Polje delay_seconds je vrijeme od posljednjeg događaja do alarma (za mjerenje "vremena do alarma").
  Pravila su opisana u docs/detection-rules.md.
#>
param(
    [string]$Es = "http://localhost:9200",
    [int]$Minutes = 15,
    [switch]$Loop,
    [int]$IntervalSeconds = 60,
    [switch]$NoStore
)

[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$auditIndex  = "travelplanner-audit-*"
$alertsIndex = "travelplanner-alerts-*"

# Action = $null znači "bilo koja akcija"; Outcome = $null znači "bilo koji ishod".
$rules = @(
    @{ Id = "R1";  Name = "Brute force: mnogo neuspjelih prijava na isti nalog";          Severity = "VISOKA";  Mitre = "T1110.001";        Action = "auth.login";              Outcome = "failure"; GroupBy = "Subject";  Threshold = 5 },
    @{ Id = "R2";  Name = "Password spraying: mnogo neuspjelih prijava sa jedne IP";       Severity = "VISOKA";  Mitre = "T1110.003";        Action = "auth.login";              Outcome = "failure"; GroupBy = "ClientIp"; Threshold = 10 },
    @{ Id = "R3";  Name = "Nalog zaključan zbog neuspjelih prijava";                       Severity = "SREDNJA"; Mitre = "T1110";            Action = "auth.lockout";            Outcome = $null;     GroupBy = "Subject";  Threshold = 1 },
    @{ Id = "R4";  Name = "Pogađanje tokena dijeljenih linkova";                           Severity = "VISOKA";  Mitre = "T1110";            Action = "share.access";            Outcome = "failure"; GroupBy = "ClientIp"; Threshold = 5 },
    @{ Id = "R5";  Name = "Masovni izvoz PDF-a od jednog korisnika";                       Severity = "SREDNJA"; Mitre = "TA0010 Exfiltr.";  Action = "plan.export_pdf";         Outcome = "success"; GroupBy = "UserId";   Threshold = 5 },
    @{ Id = "R6";  Name = "Ponovljeno odbijanje pristupa tuđim podacima";                  Severity = "SREDNJA"; Mitre = "TA0007 Discovery"; Action = $null;                     Outcome = "denied";  GroupBy = "UserId";   Threshold = 5 },
    @{ Id = "R7";  Name = "Ponovljeni zahtjevi bez važeće prijave (401)";                  Severity = "SREDNJA"; Mitre = "T1078";            Action = "access.unauthorized";     Outcome = $null;     GroupBy = "ClientIp"; Threshold = 5 },
    @{ Id = "R8";  Name = "Pogrešna interna tajna (direktan poziv servisa)";               Severity = "VISOKA";  Mitre = "T1190";            Action = "internal.secret_failure"; Outcome = $null;     GroupBy = "Service";  Threshold = 1 },
    @{ Id = "R9";  Name = "Promjena uloge korisnika (eskalacija privilegija)";             Severity = "VISOKA";  Mitre = "T1098";            Action = "user.role_change";        Outcome = "success"; GroupBy = "Subject";  Threshold = 1 },
    @{ Id = "R10"; Name = "Pokušaj pristupa internom endpointu kroz gateway";              Severity = "VISOKA";  Mitre = "T1190";            Action = "gateway.blocked_internal"; Outcome = $null;    GroupBy = "ClientIp"; Threshold = 1 },
    @{ Id = "R11"; Name = "Greške servisa iza gateway-a (5xx)";                            Severity = "SREDNJA"; Mitre = "T1499 dostupnost"; Action = "gateway.upstream_error";  Outcome = $null;     GroupBy = "Path";     Threshold = 5 }
)

function Invoke-Es([string]$Method, [string]$Path, $BodyObject) {
    $json  = $BodyObject | ConvertTo-Json -Depth 10 -Compress
    $bytes = [System.Text.Encoding]::UTF8.GetBytes($json)   # UTF-8 i u Windows PowerShellu 5.1 (č, ć, ž u nazivima)
    return Invoke-RestMethod -Method $Method -Uri "$Es/$Path" -ContentType "application/json; charset=utf-8" -Body $bytes
}

function Get-Buckets($rule) {
    $filters = @(@{ range = @{ '@timestamp' = @{ gte = "now-$($Minutes)m" } } })
    if ($rule.Action)  { $filters += @{ term = @{ AuditAction  = $rule.Action } } }
    if ($rule.Outcome) { $filters += @{ term = @{ AuditOutcome = $rule.Outcome } } }

    $body = @{
        size  = 0
        query = @{ bool = @{ filter = $filters } }
        aggs  = @{ g = @{
            terms = @{ field = $rule.GroupBy; min_doc_count = $rule.Threshold; size = 20 }
            aggs  = @{ first = @{ min = @{ field = '@timestamp' } }; last = @{ max = @{ field = '@timestamp' } } }
        } }
    }
    $r = Invoke-Es "Post" "$auditIndex/_search" $body
    return @($r.aggregations.g.buckets)
}

# Vrijeme (epoch ms) posljednjeg događaja koji je već prijavljen za isto pravilo i grupu (0 ako alarma nema).
function Get-LastReportedEvent($rule, [string]$key) {
    $body = @{
        size  = 0
        query = @{ bool = @{ filter = @(
            @{ range = @{ last_event = @{ gte = "now-$($Minutes)m" } } },
            @{ term  = @{ rule_id = $rule.Id } },
            @{ term  = @{ group_value = $key } }
        ) } }
        aggs  = @{ m = @{ max = @{ field = "last_event" } } }
    }
    try {
        $r = Invoke-Es "Post" "$alertsIndex/_search?allow_no_indices=true&ignore_unavailable=true" $body
        if ($r.aggregations.m.value) { return [double]$r.aggregations.m.value }
    } catch { }
    return 0
}

function Save-Alert($rule, [string]$key, [int]$count, $bucket, [double]$delay) {
    $now = (Get-Date).ToUniversalTime()
    $doc = @{
        '@timestamp'   = $now.ToString("o")
        rule_id        = $rule.Id
        rule_name      = $rule.Name
        severity       = $rule.Severity
        mitre          = $rule.Mitre
        group_field    = $rule.GroupBy
        group_value    = $key
        event_count    = $count
        window_minutes = $Minutes
        first_event    = $bucket.first.value_as_string
        last_event     = $bucket.last.value_as_string
        delay_seconds  = [math]::Round($delay, 1)
    }
    $index = "travelplanner-alerts-" + $now.ToString("yyyy.MM.dd")
    Invoke-Es "Post" "$index/_doc?refresh=true" $doc | Out-Null
}

function Invoke-Detections {
    Write-Host ("Provjera pravila detekcije, zadnjih {0} min ({1})  {2}`n" -f $Minutes, $Es, (Get-Date).ToString("HH:mm:ss"))
    $active = 0; $new = 0

    foreach ($rule in $rules) {
        try {
            $buckets = Get-Buckets $rule
        } catch {
            Write-Host "[$($rule.Id)] $($rule.Name) : GREŠKA pri upitu ($($_.Exception.Message))" -ForegroundColor Red
            continue
        }

        if ($buckets.Count -eq 0) {
            Write-Host "[ OK ] $($rule.Id)  $($rule.Name)" -ForegroundColor DarkGray
            continue
        }

        $color = if ($rule.Severity -eq "VISOKA") { "Red" } else { "Yellow" }
        Write-Host "[ALERT] $($rule.Id)  $($rule.Name)  (ozbiljnost: $($rule.Severity); MITRE: $($rule.Mitre))" -ForegroundColor $color

        foreach ($b in $buckets) {
            $active++
            $key   = [string]$b.key
            $count = [int]$b.doc_count
            $delay = 0
            if ($b.last.value_as_string) {
                $delay = ((Get-Date).ToUniversalTime() - ([DateTimeOffset]::Parse($b.last.value_as_string)).UtcDateTime).TotalSeconds
            }

            $status = ""
            if (-not $NoStore) {
                if ([double]$b.last.value -gt (Get-LastReportedEvent $rule $key)) {
                    try { Save-Alert $rule $key $count $b $delay; $new++; $status = "  [NOVI alarm, {0:N0} s od posljednjeg događaja]" -f $delay }
                    catch { $status = "  [alarm nije upisan: $($_.Exception.Message)]" }
                } else {
                    $status = "  [već prijavljeno]"
                }
            }
            Write-Host ("        {0} = {1}  ->  {2} događaja u {3} min{4}" -f $rule.GroupBy, $key, $count, $Minutes, $status) -ForegroundColor $color
        }
    }

    Write-Host ""
    if ($active -gt 0) {
        $msg = "Ukupno aktivnih alarma: $active"
        if (-not $NoStore) { $msg += " (novih: $new)" }
        Write-Host $msg -ForegroundColor Red
    } else {
        Write-Host "Nema aktivnih alarma." -ForegroundColor Green
    }
}

do {
    Invoke-Detections
    if ($Loop) { Write-Host "`n--- sljedeća provjera za $IntervalSeconds s (Ctrl+C za kraj) ---`n"; Start-Sleep -Seconds $IntervalSeconds }
} while ($Loop)

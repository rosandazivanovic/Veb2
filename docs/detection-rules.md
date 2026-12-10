# Pravila detekcije

Pravila rade nad audit događajima u Elasticsearchu (indeks `travelplanner-audit-*`).
Skripta ih izvršava i nove alarme upisuje u indeks `travelplanner-alerts-*`; mogu se pokrenuti i ručno u Kibani (Discover, KQL).

Skripta: `siem/detections/run-detections.ps1 [-Minutes 15] [-Loop] [-IntervalSeconds 60] [-NoStore]`.
Napadi za provjeru: `siem/detections/simulate-attacks.ps1` (vidi komentar na vrhu skripte).

| ID | Pravilo | Uslov (u zadnjih N min) | Ozbiljnost | MITRE ATT&CK |
|---|---|---|---|---|
| R1 | Brute force na jedan nalog | ≥ 5 `auth.login` sa `failure` za isti `Subject` (email) | Visoka | T1110.001 |
| R2 | Password spraying | ≥ 10 `auth.login` sa `failure` sa iste `ClientIp` | Visoka | T1110.003 |
| R3 | Zaključan nalog | ≥ 1 `auth.lockout` za isti `Subject` | Srednja | T1110 |
| R4 | Pogađanje share tokena | ≥ 5 `share.access` sa `failure` sa iste `ClientIp` | Visoka | T1110 |
| R5 | Masovni izvoz PDF-a | ≥ 5 `plan.export_pdf` sa `success` za istog `UserId` | Srednja | TA0010 Exfiltration |
| R6 | Ponovljeno odbijanje pristupa | ≥ 5 događaja sa ishodom `denied` (bilo koja akcija: 403, tuđi plan, tuđi PDF, izmjena stavke koja ne pripada planu...) za istog `UserId` | Srednja | TA0007 Discovery |
| R7 | Zahtjevi bez važeće prijave | ≥ 5 `access.unauthorized` sa iste `ClientIp` | Srednja | T1078 |
| R8 | Pogrešna interna tajna | ≥ 1 `internal.secret_failure` | Visoka | T1190 |
| R9 | Promjena uloge | ≥ 1 `user.role_change` sa `success` | Visoka | T1098 |
| R10 | Interni endpoint kroz gateway | ≥ 1 `gateway.blocked_internal` sa iste `ClientIp` | Visoka | T1190 |
| R11 | Greške servisa (5xx) | ≥ 5 `gateway.upstream_error` za istu putanju | Srednja | T1499 (dostupnost) |

Pragovi su izabrani za ovu aplikaciju (mali broj korisnika). U stvarnom okruženju se podešavaju
prema uobičajenom saobraćaju, da se izbjegnu lažni alarmi.

## Alarmi

Svaki novi alarm je dokument u `travelplanner-alerts-<datum>` sa poljima `rule_id`, `rule_name`, `severity`,
`mitre`, `group_field`, `group_value`, `event_count`, `first_event`, `last_event` i `delay_seconds`
(vrijeme od posljednjeg događaja do alarma). Isti alarm se ne upisuje ponovo dok se broj događaja ne poveća.
U Kibani napravi Data View `travelplanner-alerts-*` (vremensko polje `@timestamp`) i dodaj tabelu alarma na dashboard.

Stalni rad: `.\run-detections.ps1 -Loop -IntervalSeconds 30` u zasebnom prozoru PowerShella.

## KQL za Kibanu (Discover)

```
AuditAction : "auth.login" and AuditOutcome : "failure"          (R1, R2)
AuditAction : "auth.lockout"                                       (R3)
AuditAction : "share.access" and AuditOutcome : "failure"          (R4)
AuditAction : "plan.export_pdf" and AuditOutcome : "success"       (R5)
AuditOutcome : "denied" and UserId : *                             (R6)
AuditAction : "access.unauthorized"                                (R7)
AuditAction : "internal.secret_failure"                            (R8)
AuditAction : "user.role_change" and AuditOutcome : "success"      (R9)
AuditAction : "gateway.blocked_internal"                           (R10)
AuditAction : "gateway.upstream_error"                             (R11)
```

Za pregled jednog zahtjeva kroz sve servise: `CorrelationId : "<id>"`.

## Zaključavanje naloga (odgovor na napad)

Nakon 5 neuspjelih prijava u 15 minuta nalog se zaključava na 15 minuta (HTTP 429, događaj `auth.lockout`).
Pokušaj se broji prije provjere lozinke, pa ni istovremeni zahtjevi ne mogu dobiti više od 5 provjera lozinke
(scenarij `ParallelBrute`). Prati se i email koji ne postoji, a za nepostojeći email se lozinka provjerava
nad lažnim hešom, da ni odgovor ni vrijeme odgovora ne otkrivaju postoji li nalog.

Ograničenja koja treba navesti u radu:
- Napadač može namjerno zaključavati tuđi nalog (denial of service nad korisnikom). Ublažava se kratkim trajanjem zaključavanja i alarmom R3.
- Stanje je u memoriji jedne instance servisa. U produkciji bi se čuvalo u dijeljenoj bazi (npr. Redis).
- Promjena uloge važi tek od sljedeće prijave: postojeći JWT važi do isteka (24 h).

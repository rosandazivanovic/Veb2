# Pravila detekcije

Pravila rade nad audit događajima u Elasticsearchu (indeks `travelplanner-audit-*`).
Mogu se pokrenuti skriptom ili ručno u Kibani (Discover, KQL).

Skripta: `siem/detections/run-detections.ps1 [-Minutes 15]`.
Napad za provjeru: `siem/detections/simulate-attacks.ps1` (vidi komentar na vrhu skripte).

| ID | Pravilo | Uslov (u zadnjih N min) | Ozbiljnost | MITRE ATT&CK |
|---|---|---|---|---|
| R1 | Brute force na jedan nalog | ≥ 5 `auth.login` sa `failure` za isti `Subject` (email) | Visoka | T1110.001 |
| R2 | Password spraying | ≥ 10 `auth.login` sa `failure` sa iste `ClientIp` | Visoka | T1110.003 |
| R3 | Zaključan nalog | ≥ 1 `auth.lockout` | Srednja | T1110 |
| R4 | Pogađanje share tokena | ≥ 5 `share.access` sa `failure` sa iste `ClientIp` | Visoka | T1110 |
| R5 | Masovni izvoz PDF-a | ≥ 5 `plan.export_pdf` sa `success` za istog `UserId` | Srednja | TA0010 Exfiltration |
| R6 | Ponovljeno odbijanje pristupa | ≥ 5 `access.forbidden` za istog `UserId` | Srednja | TA0007 Discovery |
| R7 | Zahtjevi bez važeće prijave | ≥ 5 `access.unauthorized` sa iste `ClientIp` | Srednja | T1078 |
| R8 | Pogrešna interna tajna | ≥ 1 `internal.secret_failure` | Visoka | T1190 |
| R9 | Promjena uloge | ≥ 1 `user.role_change` | Visoka | T1098 |

Pragovi su izabrani za ovu aplikaciju (mali broj korisnika). U stvarnom okruženju se podešavaju
prema uobičajenom saobraćaju, da se izbjegnu lažni alarmi.

## KQL za Kibanu (Discover)

```
AuditAction : "auth.login" and AuditOutcome : "failure"
AuditAction : "auth.lockout"
AuditAction : "share.access" and AuditOutcome : "failure"
AuditAction : "plan.export_pdf"
AuditAction : "access.forbidden" or AuditAction : "access.unauthorized"
AuditAction : "internal.secret_failure"
```

Za pregled jednog zahtjeva kroz sve servise: `CorrelationId : "<id>"`.

## Zaključavanje naloga (odgovor na napad)

Nakon 5 neuspjelih prijava u 15 minuta nalog se zaključava na 15 minuta (HTTP 429, događaj `auth.lockout`).
Prati se i email koji ne postoji, da odgovor ne otkriva postoji li nalog.

Ograničenja koja treba navesti u radu:
- Napadač može namjerno zaključavati tuđi nalog (denial of service nad korisnikom). Ublažava se kratkim trajanjem zaključavanja i alarmom R3.
- Stanje je u memoriji jedne instance servisa. U produkciji bi se čuvalo u dijeljenoj bazi (npr. Redis).

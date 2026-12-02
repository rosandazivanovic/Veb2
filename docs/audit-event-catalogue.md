# Katalog bezbjednosnih događaja (audit)

Svaki servis upisuje bezbjednosne događaje u JSON fajl `audit-<servis>-<datum>.json`
(zadani folder `C:\TravelPlannerLogs`, podešava se ključem `Audit:LogDirectory`).
Jedan red u fajlu je jedan događaj, spreman za slanje u SIEM.

## Polja svakog događaja

| Polje | Značenje |
|---|---|
| `@t` | Vrijeme događaja |
| `Service` | Servis koji je upisao događaj (user, travel, expense, checklist, gateway) |
| `AuditAction` | Naziv događaja (tabela ispod) |
| `AuditOutcome` | `success`, `failure` ili `denied` |
| `UserId`, `UserRole` | Prijavljeni korisnik (prazno ako zahtjev nije autentifikovan) |
| `Subject` | Na šta se događaj odnosi (email pri prijavi, `planId:5`, `userId:3`, otisak tokena) |
| `ClientIp` | IP adresa klijenta (prvi unos iz `X-Forwarded-For`, inače direktni pozivalac) |
| `ForwardedFor` | Sirova vrijednost `X-Forwarded-For` (može biti lažirana ako se zaobiđe gateway) |
| `CorrelationId` | Isti ID kroz sve servise za jedan korisnikov zahtjev |
| `Method`, `Path` | HTTP metoda i putanja |
| `Detail` | Kratak razlog (npr. `invalid_credentials`), nikad lozinka ni cijeli token |
| `UserAgent` | Preglednik/klijent |

Tokeni dijeljenih linkova se nikad ne upisuju, samo kratki SHA-256 otisak (`token:ab12cd34`),
da se isti token može prepoznati u više događaja.

## Implementirani događaji

| Događaj (`AuditAction`) | Servis | Ishodi | Prijetnja koju pokriva |
|---|---|---|---|
| `auth.login` | user | success, failure | Brute force, pogađanje lozinki (credential stuffing) |
| `auth.lockout` | user | denied, failure | Zaključan nalog nakon 5 neuspjelih prijava u 15 min (zaštita od brute force-a); `failure` = trenutak zaključavanja, `denied` = pokušaj prijave dok je nalog zaključan |
| `auth.register` | user | success, failure (`email_exists`) | Masovna registracija, provjera postojanja naloga |
| `access.unauthorized` | svi | denied | Nevažeći ili istekao token, pristup bez prijave (HTTP 401) |
| `access.forbidden` | svi | denied | Pristup tuđim resursima, nedovoljna prava (HTTP 403) |
| `user.role_change` | user | success, failure, denied | Eskalacija privilegija, zloupotreba admin naloga |
| `user.delete` | user | success, failure, denied | Zloupotreba admin naloga, uništavanje podataka |
| `plan.delete` | travel | success, failure, denied | Brisanje tuđih planova, uništavanje podataka |
| `plan.delete_all_for_user` | travel | success | Masovno brisanje (interni poziv pri brisanju korisnika) |
| `plan.cleanup` | expense, checklist | success | Potvrda da su podaci obrisani pri brisanju plana (isti `CorrelationId` kao `plan.delete`) |
| `plan.export_pdf` | travel | success, failure, denied | Izvlačenje podataka (data exfiltration) |
| `share.create` | travel | success, denied | Neovlašteno dijeljenje tuđeg plana |
| `share.access` | travel | success, failure | Pogađanje tokena dijeljenih linkova |
| `share.write` | travel | success | Izmjene podataka preko dijeljenog linka sa pravom izmjene |
| `internal.secret_failure` | travel, expense, checklist | denied | Zaobilaženje gateway-a, pogrešna interna tajna |

## Planirani događaji (sljedeće faze)

- Razlog odbijanja JWT tokena (istekao, loš potpis) iz `JwtBearerEvents`.
- Admin pregleda ili izvozi tuđi plan.
- Ograničenje broja zahtjeva (rate limiting) na gateway-u.
- Pristupni log gateway-a (svaki zahtjev: putanja, status, trajanje).

## Correlation ID

Gateway svakom zahtjevu dodjeljuje novi `X-Correlation-Id` (ne vjeruje vrijednosti koju pošalje klijent).
Servisi ga prihvataju i prosljeđuju u pozivima prema drugim servisima, a vraća se i u odgovoru.
Zato se jedan korisnikov zahtjev može pratiti kroz sve servise pretragom po `CorrelationId`.

## Kako provjeriti da radi

1. Napravi folder `C:\TravelPlannerLogs` (ili ga servis sam napravi).
2. Pokreni aplikaciju, pa se prijavi sa pogrešnom lozinkom.
3. U folderu otvori `audit-user-<datum>.json`: treba da postoji red sa `"AuditAction":"auth.login"` i `"AuditOutcome":"failure"`.
4. U odgovoru na zahtjev (alat za razvoj u pregledniku, tab Network) provjeri zaglavlje `X-Correlation-Id`.

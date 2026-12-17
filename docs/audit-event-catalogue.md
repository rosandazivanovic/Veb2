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
| `ClientIp` | IP adresa klijenta: prvi unos iz `X-Forwarded-For` **samo ako je zahtjev stigao od našeg proxy-ja** (loopback, adresa samog računara, npr. link-local adresa SF reverse proxy-ja, ili `Audit:TrustedProxies`), inače adresa direktnog pozivaoca. Gateway zaglavlju nikad ne vjeruje. |
| `ForwardedFor` | Sirova vrijednost `X-Forwarded-For` (čuva se radi istrage, i kada joj se ne vjeruje) |
| `CorrelationId` | Isti ID kroz sve servise za jedan korisnikov zahtjev |
| `Method`, `Path` | HTTP metoda i putanja |
| `Detail` | Kratak razlog (npr. `invalid_credentials`, `token_expired`) ili ID stavke i pravo pristupa (`itemId:41;via=owner`), nikad lozinka, cijeli token ni sadržaj polja |
| `UserAgent` | Preglednik/klijent |

Tokeni dijeljenih linkova se nikad ne upisuju, samo kratki SHA-256 otisak (`token:ab12cd34`),
da se isti token može prepoznati u više događaja.

## Implementirani događaji

| Događaj (`AuditAction`) | Servis | Ishodi | Prijetnja koju pokriva |
|---|---|---|---|
| `auth.login` | user | success, failure | Brute force, pogađanje lozinki (credential stuffing) |
| `auth.lockout` | user | denied, failure | Zaključan nalog nakon 5 neuspjelih prijava u 15 min (zaštita od brute force-a); `failure` = trenutak zaključavanja, `denied` = pokušaj prijave dok je nalog zaključan |
| `auth.register` | user | success, failure (`email_exists`) | Masovna registracija, provjera postojanja naloga |
| `access.unauthorized` | svi | denied | Pristup bez prijave ili sa nevažećim tokenom (HTTP 401). `Detail`: `no_token`, `token_expired`, `token_bad_signature`, `token_malformed`, `token_bad_issuer`, `token_bad_audience`, `token_invalid` |
| `access.forbidden` | svi | denied | Pristup tuđim resursima, nedovoljna prava (HTTP 403) |
| `user.role_change` | user | success, failure, denied | Eskalacija privilegija, zloupotreba admin naloga |
| `user.delete` | user | success, failure, denied | Zloupotreba admin naloga, uništavanje podataka |
| `plan.create` | travel | success | Trag o tome ko je napravio plan (`Subject`: `planId` novog plana) |
| `plan.read` | travel | success, denied | `denied`: čitanje tuđeg ili nepostojećeg plana (IDOR). `success` samo kada admin otvori tuđi plan (`Detail`: `admin_access;ownerId:8`); vlasnikovo čitanje se ne bilježi |
| `plan.update` | travel | success, denied | Ko je i kojim pravom izmijenio plan (`via=owner` / `via=admin`); `denied` = tuđi ili nepostojeći plan |
| `plan.delete` | travel | success, denied | Brisanje tuđih planova, uništavanje podataka; admin koji briše tuđi plan dobija `admin_access;ownerId:<id>`. Plan se briše prvo, pa troškovi i lista u drugim servisima |
| `plan.delete_all_for_user` | travel | success | Masovno brisanje (interni poziv pri brisanju korisnika) |
| `plan.cleanup` | expense, checklist, travel | success, failure | `success` (expense, checklist): podaci obrisani pri brisanju plana, isti `CorrelationId` kao `plan.delete`. `failure` (travel): plan je obrisan, ali drugi servis nije očistio svoje podatke, `Detail`: `pending:expenses,checklist`; ti podaci su nedostupni korisnicima i čiste se ručno |
| `plan.export_pdf` | travel | success, failure, denied | Izvlačenje podataka (data exfiltration) |
| `share.create` | travel | success, denied | Neovlašteno dijeljenje tuđeg plana |
| `share.access` | travel, expense, checklist | success, failure | Pogađanje tokena dijeljenih linkova (i preko `X-Shared-Token` na destinacije, aktivnosti, troškove i listu) |
| `share.revoke` | travel | success, denied | Vlasnik je opozvao sve linkove plana (`Detail`: `revoked:<broj>`); `denied` = tuđi plan |
| `share.write` | travel | success | Izmjene podataka preko dijeljenog linka sa pravom izmjene |
| `activity.create`, `activity.update`, `activity.delete` | travel | success, denied | Ko je dodao, izmijenio ili obrisao aktivnost |
| `destination.create`, `destination.update`, `destination.delete` | travel | success, denied | Isto za destinacije |
| `expense.create`, `expense.update`, `expense.delete` | expense | success, denied | Isto za troškove (manipulacija finansijskim podacima) |
| `checklist.create`, `checklist.update`, `checklist.delete` | checklist | success, denied | Isto za listu stvari; `update` je označavanje stavke (`toggle;completed:true`) |
| `internal.secret_failure` | travel, expense, checklist | denied | Direktan poziv servisa mimo gateway-a sa pogrešnom internom tajnom |
| `gateway.blocked_internal` | gateway | denied | Pokušaj pozivanja internog endpointa kroz gateway (`access-check`, `internal/by-user`, `expenses/total`, `/api/internal/*`, brisanje svih troškova/stavki plana); gateway vraća 404 |
| `gateway.upstream_error` | gateway | failure | Servis iza gateway-a vratio 5xx (nedostupan, timeout 504) |
| `gateway.rate_limited` | gateway | denied | Klijent (IP) je prešao ograničenje zahtjeva u minuti; odgovor 429. `Detail`: `group:<grupa>;limit:<n>/min`, grupa je auth, share, pdf ili general. Granice su u `RateLimiting` u appsettings gateway-a |
| `service.error` | user, travel, expense, checklist | failure | Neobrađen izuzetak ili odgovor 5xx u samom servisu. `Detail`: tip izuzetka (npr. `DbUpdateException<SqlException`) ili `http_503`; poruka izuzetka se ne upisuje jer može sadržati podatke |
| `service.heartbeat` | svi | success | Znak života svakih 60 s (`Audit:HeartbeatSeconds`, 0 = isključeno), `Detail`: `uptime_min:<n>`. Kad prestane stizati, okida R12 (servis pao ili logovi ne stižu) |

Za izmjene stavki (`activity.*`, `destination.*`, `expense.*`, `checklist.*`) `Subject` je uvijek `planId:<id>`, a `Detail`
ID stavke i pravo kojim je izmjena napravljena: `via=owner` (vlasnik), `via=admin` ili `via=share_link` (dijeljeni link,
tada je `UserId` prazan, a isti zahtjev ima i `share.write` sa otiskom tokena). Ishod `denied` sa `not_found_in_plan` znači
da stavka ne pripada tom planu (npr. pokušaj izmjene tuđe stavke) i broji se u pravilo R6. Sadržaj polja (naziv, iznos,
opis) se ne upisuje, samo ID-jevi. Pretraga svih izmjena jednog plana u Kibani: `Subject : "planId:13"`.

## Planirani događaji (sljedeće faze)

- Ograničenje broja zahtjeva (rate limiting) na gateway-u.
- Potpuni pristupni log gateway-a (svaki zahtjev: putanja, status, trajanje); sada se bilježe samo 5xx i blokirani interni pozivi.

## Correlation ID

Gateway svakom zahtjevu dodjeljuje novi `X-Correlation-Id` (ne vjeruje vrijednosti koju pošalje klijent).
Servisi ga prihvataju samo od našeg proxy-ja (direktan poziv mimo gateway-a dobija novi ID) i prosljeđuju ga
u pozivima prema drugim servisima, a vraća se i u odgovoru. Frontend ga prikazuje uz greške servera
("kod greške"), pa se prijavljena greška pronalazi u Kibani pretragom `CorrelationId : "<kod>"`.
Zato se jedan korisnikov zahtjev može pratiti kroz sve servise pretragom po `CorrelationId`.

## Kako provjeriti da radi

1. Napravi folder `C:\TravelPlannerLogs` (ili ga servis sam napravi).
2. Pokreni aplikaciju, pa se prijavi sa pogrešnom lozinkom.
3. U folderu otvori `audit-user-<datum>.json`: treba da postoji red sa `"AuditAction":"auth.login"` i `"AuditOutcome":"failure"`.
4. U odgovoru na zahtjev (alat za razvoj u pregledniku, tab Network) provjeri zaglavlje `X-Correlation-Id`.

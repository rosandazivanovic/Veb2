# SIEM: Elastic Stack za Travel Planner

Pokreće Elasticsearch, Kibanu i Filebeat u Dockeru. Filebeat čita audit događaje koje servisi
upisuju u `C:\TravelPlannerLogs\audit-*.json` i šalje ih u Elasticsearch, a Kibana ih prikazuje.

## Pokretanje
1. Pokreni Docker Desktop (čekaj "Engine running").
2. Samo prvi put, u ovom folderu: `.\new-env.ps1` (napravi `.env` sa nasumičnim lozinkama; fajl nije u gitu).
3. U ovom folderu: `docker compose up -d`
   (kratkotrajni kontejner `tp-es-setup` podesi brisanje podataka nakon 30 dana i indeks alarma, a
   `tp-kibana-setup` uveze Kibana objekte iz `setup/kibana-objects.ndjson`; oba se zatim ugase)
4. Sačekaj 1 do 2 minute, pa otvori http://localhost:5601 (Kibana) i prijavi se kao `tp_analyst`
   (samo čitanje) ili `elastic` (administrator); lozinke su u `.env`.
5. Sve je već napravljeno, ništa se ne podešava ručno:
   - Data View-ovi **TravelPlanner Audit** (`travelplanner-audit-*`) i **TravelPlanner Alarmi** (`travelplanner-alerts-*`);
   - dashboard **TravelPlanner SIEM** (neuspjele prijave kroz vrijeme, događaji po tipu, odbijeni zahtjevi po IP,
     alarmi po pravilu, heartbeat servisa);
   - sačuvana pretraga **Audit pregled** u Discoveru.
6. Otvori **Discover**: tu su svi događaji. Pretraga po korisniku, akciji ili `CorrelationId`.
   Heartbeat stvara 5 zapisa u minuti; za lakši pregled dodaj `not AuditAction : "service.heartbeat"`.

Ako u Kibani izmijeniš dashboard i želiš da izmjena ostane u repozitoriju: Stack Management, Saved objects,
označi četiri objekta, Export (sa related objects), pa sadržaj snimi u `setup/kibana-objects.ndjson`.
Provjera uvoza: `docker logs tp-kibana-setup`.

## Detekcija
Iz foldera `detections`:
- `.\run-detections.ps1` jednom provjeri sva pravila i nove alarme upiše u `travelplanner-alerts-*`;
- `.\run-detections.ps1 -Loop -IntervalSeconds 30` radi stalno (Ctrl+C za kraj);
- `.\simulate-attacks.ps1` simulira napade (scenariji su opisani na vrhu skripte).

Pravila su opisana u `docs/detection-rules.md`.

## Bezbjednost
Uključena je prijava i kontrola pristupa (`xpack.security`). Svaka komponenta ima svoj nalog:

| Nalog | Uloga | Smije |
|---|---|---|
| `tp_filebeat` | `travelplanner_writer` | samo dodaje audit događaje; ne može ih čitati, mijenjati ni brisati |
| `tp_detector` | `travelplanner_detector` | čita audit događaje, dodaje i čita alarme (`run-detections.ps1`) |
| `tp_analyst` | `viewer` | samo čitanje u Kibani (Discover, dashboard) |
| `elastic` | `superuser` | administracija; koristi se samo za podešavanje |

Audit događaje tako može obrisati samo administrator, a ne nalog kojim ih aplikacija šalje ni nalog detekcije.
Portovi su i dalje vezani samo za `127.0.0.1`; TLS nije uključen jer sve radi na jednom računaru.
Audit događaji i alarmi se brišu nakon 30 dana (ILM politika `travelplanner-30d`), kao i lokalni fajlovi.

## Zaustavljanje
`docker compose down` (podaci ostaju). `docker compose down -v` briše i sve prikupljene događaje.

## Ako Elasticsearch ne starta
Greška o `vm.max_map_count`: u PowerShellu pokreni
`wsl -d docker-desktop sysctl -w vm.max_map_count=262144` pa ponovo `docker compose up -d`.

# SIEM: Elastic Stack za Travel Planner

Pokreće Elasticsearch, Kibanu i Filebeat u Dockeru. Filebeat čita audit događaje koje servisi
upisuju u `C:\TravelPlannerLogs\audit-*.json` i šalje ih u Elasticsearch, a Kibana ih prikazuje.

## Pokretanje
1. Pokreni Docker Desktop (čekaj "Engine running").
2. U ovom folderu: `docker compose up -d`
   (kratkotrajni kontejner `tp-es-setup` jednom podesi brisanje podataka nakon 30 dana i indeks alarma, pa se ugasi)
3. Sačekaj 1 do 2 minute, pa otvori http://localhost:5601 (Kibana).
4. Jednom napravi Data View: Kibana, Stack Management, Data Views, Create data view:
   naziv `travelplanner-audit-*`, vremensko polje `@timestamp`.
5. Otvori **Discover**: tu su svi događaji. Pretraga po korisniku, akciji ili `CorrelationId`.
6. Za alarme napravi još jedan Data View: `travelplanner-alerts-*`, vremensko polje `@timestamp`.

## Detekcija
Iz foldera `detections`:
- `.\run-detections.ps1` jednom provjeri sva pravila i nove alarme upiše u `travelplanner-alerts-*`;
- `.\run-detections.ps1 -Loop -IntervalSeconds 30` radi stalno (Ctrl+C za kraj);
- `.\simulate-attacks.ps1` simulira napade (scenariji su opisani na vrhu skripte).

Pravila su opisana u `docs/detection-rules.md`.

## Bezbjednost lokalnog okruženja
Elasticsearch i Kibana rade bez lozinke, pa su portovi vezani samo za `127.0.0.1` i nisu dostupni
drugim računarima u mreži. U produkciji treba uključiti `xpack.security` (TLS, korisnici, uloge).
Audit događaji i alarmi se brišu nakon 30 dana (ILM politika `travelplanner-30d`), kao i lokalni fajlovi.

## Zaustavljanje
`docker compose down` (podaci ostaju). `docker compose down -v` briše i sve prikupljene događaje.

## Ako Elasticsearch ne starta
Greška o `vm.max_map_count`: u PowerShellu pokreni
`wsl -d docker-desktop sysctl -w vm.max_map_count=262144` pa ponovo `docker compose up -d`.

# SIEM: Elastic Stack za Travel Planner

Pokreće Elasticsearch, Kibanu i Filebeat u Dockeru. Filebeat čita audit događaje koje servisi
upisuju u `C:\TravelPlannerLogs\audit-*.json` i šalje ih u Elasticsearch, a Kibana ih prikazuje.

## Pokretanje
1. Pokreni Docker Desktop (čekaj "Engine running").
2. U ovom folderu: `docker compose up -d`
3. Sačekaj 1 do 2 minute, pa otvori http://localhost:5601 (Kibana).
4. Jednom napravi Data View: Kibana, Stack Management, Data Views, Create data view:
   naziv `travelplanner-audit-*`, vremensko polje `@timestamp`.
5. Otvori **Discover**: tu su svi događaji. Pretraga po korisniku, akciji ili `CorrelationId`.

## Zaustavljanje
`docker compose down` (podaci ostaju). `docker compose down -v` briše i sve prikupljene događaje.

## Ako Elasticsearch ne starta
Greška o `vm.max_map_count`: u PowerShellu pokreni
`wsl -d docker-desktop sysctl -w vm.max_map_count=262144` pa ponovo `docker compose up -d`.

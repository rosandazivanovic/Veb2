#!/bin/bash
# Jednokratno podešavanje Elasticsearcha (pokreće ga servis es-setup iz docker-compose.yml):
#  1. ILM politika: audit događaji i alarmi se brišu nakon 30 dana (isto kao lokalni fajlovi, GDPR - ograničenje čuvanja);
#  2. šablon za audit događaje (travelplanner-audit-*): data stream kao i ranije (Filebeat 8), tekstualna polja su
#     keyword, da rade term upiti i agregacije;
#  3. šablon za alarme koje upisuje run-detections.ps1 (travelplanner-alerts-*);
#  4. politika se dodjeljuje i audit indeksima koji već postoje;
#  5. uloge i nalozi sa najmanjim potrebnim pravima (Filebeat, detekcija, analitičar) i lozinka za kibana_system.
# Ako Elasticsearch odbije zahtjev, ispisuje se njegov odgovor i skripta staje. Lozinke dolaze iz siem/.env.
ES=${ES:-http://elasticsearch:9200}
AUTH="elastic:${ELASTIC_PASSWORD}"

put() {
  local label=$1 path=$2 body=$3 code
  code=$(curl -s -u "$AUTH" -o /tmp/odgovor -w '%{http_code}' -X PUT "$ES/$path" -H 'Content-Type: application/json' -d "$body")
  if [ "$code" -lt 200 ] || [ "$code" -ge 300 ]; then
    echo "GREŠKA: $label (HTTP $code)"
    cat /tmp/odgovor; echo
    exit 1
  fi
  echo "$label: ok"
}

put "ILM politika travelplanner-30d" "_ilm/policy/travelplanner-30d" '{
  "policy": { "phases": { "delete": { "min_age": "30d", "actions": { "delete": {} } } } }
}'

# Isti naziv kao šablon koji je ranije pravio Filebeat, pa ga zamjenjuje. Postojeći dnevni indeksi su
# data streamovi, pa i ovaj šablon mora imati data_stream (Elasticsearch inače odbija izmjenu).
put "Šablon travelplanner-audit" "_index_template/travelplanner-audit" '{
  "index_patterns": ["travelplanner-audit-*"],
  "data_stream": {},
  "priority": 200,
  "template": {
    "settings": { "number_of_replicas": 0, "index.lifecycle.name": "travelplanner-30d" },
    "mappings": {
      "date_detection": false,
      "dynamic_templates": [
        { "strings_as_keyword": { "match_mapping_type": "string", "mapping": { "type": "keyword", "ignore_above": 1024 } } }
      ],
      "properties": { "@timestamp": { "type": "date" } }
    }
  }
}'

put "Šablon travelplanner-alerts" "_index_template/travelplanner-alerts" '{
  "index_patterns": ["travelplanner-alerts-*"],
  "priority": 200,
  "template": {
    "settings": { "number_of_replicas": 0, "index.lifecycle.name": "travelplanner-30d" },
    "mappings": { "properties": {
      "@timestamp":  { "type": "date" },
      "rule_id":     { "type": "keyword" },
      "rule_name":   { "type": "keyword" },
      "severity":    { "type": "keyword" },
      "mitre":       { "type": "keyword" },
      "group_field": { "type": "keyword" },
      "group_value": { "type": "keyword" },
      "event_count": { "type": "integer" },
      "window_minutes": { "type": "integer" },
      "first_event": { "type": "date" },
      "last_event":  { "type": "date" },
      "delay_seconds": { "type": "float" }
    } }
  }
}'

# Indeksi koji su nastali prije uvođenja politike (ako ih nema, ne radi ništa).
put "Postojeći audit indeksi" "travelplanner-audit-*/_settings?allow_no_indices=true&expand_wildcards=all" '{
  "index.lifecycle.name": "travelplanner-30d"
}'

# ---------------- Uloge i nalozi ----------------
# Filebeat: samo dodavanje događaja (create_doc), bez čitanja, izmjene i brisanja.
put "Uloga travelplanner_writer" "_security/role/travelplanner_writer" '{
  "cluster": ["monitor", "read_ilm", "read_pipeline"],
  "indices": [ { "names": ["travelplanner-audit-*"], "privileges": ["create_doc", "auto_configure", "view_index_metadata"] } ]
}'

# Detekcija: čita audit događaje, dodaje i čita alarme. Ne može mijenjati ni brisati audit događaje.
put "Uloga travelplanner_detector" "_security/role/travelplanner_detector" '{
  "indices": [
    { "names": ["travelplanner-audit-*"],  "privileges": ["read", "view_index_metadata"] },
    { "names": ["travelplanner-alerts-*"], "privileges": ["read", "create_doc", "create_index", "auto_configure", "view_index_metadata"] }
  ]
}'

user() {
  local name=$1 password=$2 roles=$3 full=$4
  if [ ${#password} -lt 8 ]; then echo "GREŠKA: lozinka za $name nije postavljena u siem/.env (najmanje 8 znakova)"; exit 1; fi
  put "Nalog $name" "_security/user/$name" "{\"password\": \"$password\", \"roles\": $roles, \"full_name\": \"$full\"}"
}
user tp_filebeat "$FILEBEAT_PASSWORD"    '["travelplanner_writer"]'   "Filebeat (slanje audit događaja)"
user tp_detector "$TP_DETECTOR_PASSWORD" '["travelplanner_detector"]' "Detekcija (run-detections.ps1)"
user tp_analyst  "$TP_ANALYST_PASSWORD"  '["viewer"]'                 "Analitičar (samo čitanje u Kibani)"

if [ ${#KIBANA_SYSTEM_PASSWORD} -lt 8 ]; then echo "GREŠKA: KIBANA_SYSTEM_PASSWORD nije postavljen u siem/.env"; exit 1; fi
put "Lozinka kibana_system" "_security/user/kibana_system/_password" "{\"password\": \"$KIBANA_SYSTEM_PASSWORD\"}"

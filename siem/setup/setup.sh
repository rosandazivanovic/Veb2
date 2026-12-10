#!/bin/bash
# Jednokratno podešavanje Elasticsearcha (pokreće ga servis es-setup iz docker-compose.yml):
#  1. ILM politika: audit događaji i alarmi se brišu nakon 30 dana (isto kao lokalni fajlovi, GDPR - ograničenje čuvanja);
#  2. šablon za audit događaje (travelplanner-audit-*): data stream kao i ranije (Filebeat 8), tekstualna polja su
#     keyword, da rade term upiti i agregacije;
#  3. šablon za alarme koje upisuje run-detections.ps1 (travelplanner-alerts-*);
#  4. politika se dodjeljuje i audit indeksima koji već postoje.
# Ako Elasticsearch odbije zahtjev, ispisuje se njegov odgovor i skripta staje.
ES=${ES:-http://elasticsearch:9200}

put() {
  local label=$1 path=$2 body=$3 code
  code=$(curl -s -o /tmp/odgovor -w '%{http_code}' -X PUT "$ES/$path" -H 'Content-Type: application/json' -d "$body")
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

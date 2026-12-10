#!/bin/bash
# Jednokratno podešavanje Elasticsearcha (pokreće ga servis es-setup iz docker-compose.yml):
#  1. ILM politika: audit događaji i alarmi se brišu nakon 30 dana (isto kao lokalni fajlovi, GDPR - ograničenje čuvanja);
#  2. šablon indeksa za alarme koje upisuje run-detections.ps1 (travelplanner-alerts-*);
#  3. politika se dodjeljuje i indeksima audit događaja koji već postoje.
set -e
ES=http://elasticsearch:9200

curl -sf -X PUT "$ES/_ilm/policy/travelplanner-30d" -H 'Content-Type: application/json' -d '{
  "policy": { "phases": { "delete": { "min_age": "30d", "actions": { "delete": {} } } } }
}' > /dev/null
echo "ILM politika travelplanner-30d: ok"

curl -sf -X PUT "$ES/_index_template/travelplanner-alerts" -H 'Content-Type: application/json' -d '{
  "index_patterns": ["travelplanner-alerts-*"],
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
}' > /dev/null
echo "Šablon travelplanner-alerts: ok"

# Indeksi koji su nastali prije uvođenja politike (ako ih nema, ne radi ništa).
curl -sf -X PUT "$ES/travelplanner-audit-*/_settings?allow_no_indices=true&expand_wildcards=all" \
  -H 'Content-Type: application/json' -d '{ "index.lifecycle.name": "travelplanner-30d" }' > /dev/null || true
echo "Postojeći audit indeksi: ok"

#!/bin/bash
# Uvoz Kibana objekata (Data View-ovi, dashboard "TravelPlanner SIEM", sačuvana pretraga "Audit pregled")
# iz kibana-objects.ndjson. Pokreće ga servis kibana-setup iz docker-compose.yml, svaki put kad se stack podigne.
# overwrite=true: postojeći objekti sa istim ID-jem se zamjenjuju verzijom iz repozitorija, ostali se ne diraju.
KB=${KB:-http://kibana:5601}
AUTH="elastic:${ELASTIC_PASSWORD}"

echo "Čekam da Kibana bude spremna..."
for i in $(seq 1 60); do
  if curl -s -u "$AUTH" "$KB/api/status" | grep -q '"level":"available"'; then break; fi
  sleep 5
done
if ! curl -s -u "$AUTH" "$KB/api/status" | grep -q '"level":"available"'; then
  echo "GREŠKA: Kibana nije spremna ni nakon 5 minuta"; exit 1
fi

# Windows (git) može pretvoriti kraj reda u CRLF; Kibana očekuje čist NDJSON.
tr -d '\r' < /setup/kibana-objects.ndjson > /tmp/kibana-objects.ndjson

code=$(curl -s -u "$AUTH" -o /tmp/odgovor -w '%{http_code}' -X POST "$KB/api/saved_objects/_import?overwrite=true" \
  -H 'kbn-xsrf: true' --form file=@/tmp/kibana-objects.ndjson)
if [ "$code" != "200" ] || ! grep -q '"success":true' /tmp/odgovor; then
  echo "GREŠKA: uvoz Kibana objekata (HTTP $code)"
  cat /tmp/odgovor; echo
  exit 1
fi
echo "Kibana objekti uvezeni: $(grep -o '"successCount":[0-9]*' /tmp/odgovor)"

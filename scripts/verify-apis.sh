#!/usr/bin/env bash
set -euo pipefail

BASE_URL="${BOOKING_API_URL:-http://localhost:8080}"
RESOURCE_ID="${RESOURCE_ID:-4282-R1}"
USER_TOKEN="${USER_TOKEN:?Set USER_TOKEN}"
ADMIN_TOKEN="${ADMIN_TOKEN:?Set ADMIN_TOKEN}"
EXPIRED_TOKEN="${EXPIRED_TOKEN:?Set EXPIRED_TOKEN}"

echo "1. Missing token -> expect 401"
test "$(curl -s -o /dev/null -w '%{http_code}' "$BASE_URL/api/bookings")" = "401"

echo "2. Expired token -> expect 401"
test "$(curl -s -o /dev/null -w '%{http_code}' -H "Authorization: Bearer $EXPIRED_TOKEN" "$BASE_URL/api/bookings")" = "401"

echo "3. Create booking (2 seats) as User -> expect 201"
CREATED_JSON=$(curl -sf -X POST "$BASE_URL/api/bookings"   -H "Authorization: Bearer $USER_TOKEN"   -H "Content-Type: application/json"   -d "{\"resourceId\":\"${RESOURCE_ID}\",\"customerName\":\"Test User\",\"seats\":2}")
BOOKING_ID=$(echo "$CREATED_JSON" | node -e "const d=JSON.parse(require('fs').readFileSync(0,'utf8')); console.log(d.bookingId);")
echo "Created bookingId=$BOOKING_ID"

echo "4. Non-admin PUT -> expect 403"
test "$(curl -s -o /dev/null -w '%{http_code}' -X PUT "$BASE_URL/api/bookings/${BOOKING_ID}"   -H "Authorization: Bearer $USER_TOKEN"   -H "Content-Type: application/json"   -d '{"seats":3}')" = "403"

echo "5. Admin PUT (3 seats) -> expect 200"
curl -sf -X PUT "$BASE_URL/api/bookings/${BOOKING_ID}"   -H "Authorization: Bearer $ADMIN_TOKEN"   -H "Content-Type: application/json"   -d '{"seats":3}' > /dev/null

echo "6. SOAP 1.1 availability query"
curl -sf -X POST "$BASE_URL/soap/availability.svc"   -H "Content-Type: text/xml; charset=utf-8"   -H 'SOAPAction: "http://scm.university.edu/events/availability/IAvailabilitySoapService/GetResourceAvailability"'   -d "<soapenv:Envelope xmlns:soapenv=\"http://schemas.xmlsoap.org/soap/envelope/\" xmlns:avail=\"http://scm.university.edu/events/availability\"><soapenv:Body><avail:GetResourceAvailability><avail:resourceId>${RESOURCE_ID}</avail:resourceId></avail:GetResourceAvailability></soapenv:Body></soapenv:Envelope>"

echo ""
echo "7. Admin DELETE -> expect 200"
curl -sf -X DELETE "$BASE_URL/api/bookings/${BOOKING_ID}"   -H "Authorization: Bearer $ADMIN_TOKEN" > /dev/null

echo "All API checks passed."

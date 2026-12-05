#!/usr/bin/env bash
# Carga los datos de prueba manual de la historia #33 en una base local o efímera.
# 1) Aplica scripts/datos-prueba-us33.sql con psql.
# 2) Con la API ya levantada sobre esa base, produce por HTTP las aprobaciones y el registro manual.
#
# Uso: PGURL="postgresql://postgres@127.0.0.1:55433/dsc_e2e_us33" API=http://localhost:5090 bash scripts/datos-prueba-us33.sh
set -euo pipefail

: "${PGURL:?Define PGURL (cadena de conexión de psql a la base de prueba)}"
API="${API:-http://localhost:5090}"
PASSWORD='Prueba2026!'
HERE="$(cd "$(dirname "$0")" && pwd)"

psql "$PGURL" -q -f "$HERE/datos-prueba-us33.sql"

login() {
    curl -sf "$API/api/v1/auth/login" -H 'Content-Type: application/json' \
        -d "{\"identifier\":\"$1\",\"password\":\"$PASSWORD\"}" |
        sed -E 's/.*"token":"([^"]+)".*/\1/'
}

enroll() {
    curl -sf -X POST "$API/api/v1/calendar/sessions/$2/enrollments" -H "Authorization: Bearer $1" |
        sed -E 's/.*"enrollmentId":([0-9]+).*/\1/'
}

record_list() {
    curl -sf -o /dev/null "$API/api/v1/sessions/$2/attendance-list" \
        -H "Authorization: Bearer $1" -H 'Content-Type: application/json' -d "$3"
}

ANA=$(login ana.quispe)
DIEGO=$(login diego.flores)
MARTA=$(login marta.choque)
SARA=$(login sara.vidal)
RITA=$(login rita.paz)

ANA_INTRO=$(enroll "$ANA" 933401)
DIEGO_INTRO=$(enroll "$DIEGO" 933401)
MARTA_METHODS=$(enroll "$MARTA" 933402)

for schedule in 933411 933412 933413; do
    diego_present=true
    [[ $schedule == 933412 ]] && diego_present=false
    record_list "$SARA" "$schedule" \
        "{\"entries\":[{\"enrollmentId\":$ANA_INTRO,\"present\":true},{\"enrollmentId\":$DIEGO_INTRO,\"present\":$diego_present}]}"
done
record_list "$SARA" 933421 "{\"entries\":[{\"enrollmentId\":$MARTA_METHODS,\"present\":true}]}"

CERT_DIR="$(mktemp -d)"
printf '%%PDF-1.4\n%% Certificado de prueba: Etica del dirigente (2025)\n%%%%EOF\n' >"$CERT_DIR/certificado-etica-2025.pdf"
# Ruta relativa: el curl de Git Bash para Windows no resuelve rutas /tmp en -F.
CERT_ID=$(cd "$CERT_DIR" && curl -sf "$API/api/v1/files" -H "Authorization: Bearer $RITA" \
    -F "file=@certificado-etica-2025.pdf;type=application/pdf" \
    -F purpose=PRIOR_MODULE_CERTIFICATE | sed -E 's/.*"id":([0-9]+).*/\1/')
rm -rf "$CERT_DIR"
curl -sf -o /dev/null "$API/api/v1/leaders/933003/prior-modules" \
    -H "Authorization: Bearer $RITA" -H 'Content-Type: application/json' \
    -d "{\"moduleId\":933104,\"approvalDate\":\"2025-03-10\",\"certificateFileId\":$CERT_ID,\"notes\":\"Curso 2025 en Cochabamba\"}"

echo "Datos de prueba #33 cargados (certificado id $CERT_ID)."

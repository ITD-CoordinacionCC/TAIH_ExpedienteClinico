#!/bin/bash
# Replica set rs0 de 3 nodos (CLAUDE.md 1.1) dentro de un solo contenedor.
# Los miembros se anuncian como localhost:27017/27018/27019; como el contenedor publica esos mismos puertos,
# la API los alcanza igual desde la máquina anfitriona en Windows, macOS o Linux, sin tocar el archivo hosts.
set -euo pipefail

PUERTOS=(27017 27018 27019)

for puerto in "${PUERTOS[@]}"; do
  mkdir -p "/data/rs/${puerto}"
  mongod --replSet rs0 --port "${puerto}" --bind_ip_all --dbpath "/data/rs/${puerto}" \
         --fork --logpath "/data/rs/${puerto}.log"
done

until mongosh --port 27017 --quiet --eval "db.adminCommand('ping').ok" >/dev/null 2>&1; do
  sleep 1
done

mongosh --port 27017 --quiet --eval '
try {
  rs.status();
  print("Replica set rs0 ya inicializado.");
} catch (e) {
  rs.initiate({
    _id: "rs0",
    members: [
      { _id: 0, host: "localhost:27017", priority: 2 },
      { _id: 1, host: "localhost:27018", priority: 1 },
      { _id: 2, host: "localhost:27019", priority: 1 }
    ]
  });
  print("Replica set rs0 inicializado.");
}'

apagar() {
  for puerto in 27019 27018 27017; do
    mongod --shutdown --dbpath "/data/rs/${puerto}" || true
  done
  exit 0
}
trap apagar SIGTERM SIGINT

tail -F /data/rs/27017.log &
wait $!

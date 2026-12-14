#!/bin/bash
# Replica set rs0 de 3 nodos (CLAUDE.md 1.1) dentro de un solo contenedor.
# Los miembros se anuncian como localhost:27017/27018/27019; como el contenedor publica esos mismos puertos,
# la API los alcanza igual desde la máquina anfitriona en Windows, macOS o Linux, sin tocar el archivo hosts.
#
# Tolerancia: en equipos con poca memoria la máquina virtual de Docker se pausa unos segundos; con los valores por
# defecto (10 s) los nodos creen que el primario murió, eligen otro y se interrumpen las escrituras en curso.
# Por eso se sube a 30 s el tiempo de heartbeat y de elección, y todos los nodos tienen la misma prioridad
# (una prioridad mayor provoca una segunda elección, "priority takeover", cuando ese nodo vuelve).
set -euo pipefail

PUERTOS=(27017 27018 27019)
URI="mongodb://localhost:27017,localhost:27018,localhost:27019/?replicaSet=rs0"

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
    settings: { heartbeatTimeoutSecs: 30, electionTimeoutMillis: 30000 },
    members: [
      { _id: 0, host: "localhost:27017" },
      { _id: 1, host: "localhost:27018" },
      { _id: 2, host: "localhost:27019" }
    ]
  });
  print("Replica set rs0 inicializado.");
}'

# Espera a que haya primario y aplica la tolerancia también a un replica set creado con la versión anterior del script.
until mongosh "${URI}" --quiet --eval "quit(db.hello().isWritablePrimary ? 0 : 1)" >/dev/null 2>&1; do
  sleep 2
done
mongosh "${URI}" --quiet --eval '
const cfg = rs.conf();
const cambia = cfg.settings.heartbeatTimeoutSecs !== 30 || cfg.settings.electionTimeoutMillis !== 30000
  || cfg.members.some(m => m.priority !== 1);
if (cambia) {
  cfg.settings.heartbeatTimeoutSecs = 30;
  cfg.settings.electionTimeoutMillis = 30000;
  cfg.members.forEach(m => { m.priority = 1; });
  rs.reconfig(cfg);
  print("Replica set rs0 reconfigurado con tolerancia de 30 s.");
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

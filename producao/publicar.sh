#!/usr/bin/env bash
# Publica a versão que está nesta pasta. Serve para a primeira vez e para as atualizações.
# Se um passo falhar, para ali, e a versão anterior continua no ar.
set -euo pipefail
cd "$(dirname "$0")"
passo() { atual=$1; printf '\n== %s\n' "$1"; }
trap 'printf "\nParou em: %s. Veja o erro acima, corrija e rode de novo.\n" "$atual" >&2' ERR

passo 'Preparando a nova versão'
docker compose pull --quiet banco porta
docker compose build --quiet --pull sistema backup

passo 'Ligando o banco'
docker compose up --detach --wait banco

passo 'Fazendo o backup antes de mudar o banco'
docker compose run --rm backup agora

passo 'Atualizando o banco'
docker compose exec -T banco psql -qU postgres -d loja -v ON_ERROR_STOP=1 -c 'SET ROLE loja_dono' -f - < banco/migracoes.sql
docker compose exec -T banco psql -qU postgres -d loja < banco/permissoes.sql

passo 'Trocando a versão'
docker compose up --detach --wait --remove-orphans

# As versões substituídas encheriam o disco com o tempo.
docker image prune --force > /dev/null

passo 'Pronto'
docker compose ps

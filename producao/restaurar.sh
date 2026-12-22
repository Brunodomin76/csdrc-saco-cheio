#!/usr/bin/env bash
# Restaura um backup num banco vazio. Sem o segundo nome, usa um banco de ensaio e não toca no que está em uso.
set -euo pipefail
cd "$(dirname "$0")"

if [ $# -lt 1 ]; then
    printf 'Use: ./restaurar.sh NOME_DO_BACKUP [BANCO]\n\nBackups guardados:\n'
    docker compose run --rm backup listar
    exit 1
fi
arquivo=$1
destino=${2:-loja_ensaio}
[[ $destino =~ ^[a-z_]+$ ]] || { echo 'O nome do banco só pode ter letras minúsculas e _.' >&2; exit 1; }
no_banco() { docker compose exec -T banco psql -qU postgres -v ON_ERROR_STOP=1 "$@"; }

docker compose up --detach --wait banco
if [ -z "$(no_banco -Atc "SELECT 1 FROM pg_database WHERE datname = '$destino'")" ]; then
    no_banco -c "CREATE DATABASE $destino OWNER loja_dono"
elif [ "$(no_banco -d "$destino" -Atc "SELECT count(*) FROM pg_tables WHERE schemaname = 'public'")" != 0 ]; then
    echo "O banco $destino já tem dados. Nada foi alterado. Veja \"Restaurar\" no README.md desta pasta." >&2
    exit 1
fi

# Uma transação só: se o arquivo vier incompleto, o banco continua vazio.
docker compose run --rm -T backup baixar "$arquivo" < /dev/null |
    docker compose exec -T banco pg_restore -U postgres --role=loja_dono --no-owner --no-acl --single-transaction --exit-on-error -d "$destino"
no_banco -d "$destino" < banco/permissoes.sql

echo "Restaurado em $destino. Confira os totais:"
no_banco -x -d "$destino" < banco/totais.sql
if [ "$destino" != loja ]; then
    no_banco -x -d loja < banco/totais.sql
fi

#!/usr/bin/env bash
# Roda dentro do contêiner "atualizacao". Os mesmos passos do publicar.sh; repetir não muda nada.
set -euo pipefail
psql -q -v ON_ERROR_STOP=1 -c 'SET client_min_messages = warning' -c 'SET ROLE loja_dono' -f /sql/migracoes.sql
psql -q -f /sql/permissoes.sql
echo 'Banco atualizado.'

#!/usr/bin/env bash
# Cria o arquivo .env com senhas sorteadas. Rode uma vez, antes da primeira publicação.
set -euo pipefail
cd "$(dirname "$0")"

if [ -e .env ]; then
    echo 'O arquivo .env já existe. Para não perder as senhas dele, nada foi alterado.' >&2
    exit 1
fi
read -rp 'Endereço do sistema, sem https:// (exemplo: sistema.sualoja.com.br): ' dominio
if ! [[ $dominio =~ ^[a-z0-9]([a-z0-9.-]*[a-z0-9])$ ]]; then
    echo 'Endereço inválido: use só letras minúsculas, números, pontos e hífens.' >&2
    exit 1
fi

sortear() { od -An -N24 -tx1 /dev/urandom | tr -d ' \n'; }
senha_dos_backups=$(sortear)
umask 077
sed -e "s/^DOMINIO=.*/DOMINIO=$dominio/" \
    -e "s/^SENHA_POSTGRES=.*/SENHA_POSTGRES=$(sortear)/" \
    -e "s/^SENHA_APP=.*/SENHA_APP=$(sortear)/" \
    -e "s/^SENHA_BACKUP=.*/SENHA_BACKUP=$(sortear)/" \
    -e "s/^BACKUP_SENHA=.*/BACKUP_SENHA=$senha_dos_backups/" .env.example > .env

cat <<FIM

Arquivo .env criado.

Guarde agora esta senha fora do servidor, num gerenciador de senhas. Sem ela, nenhum backup abre:

  $senha_dos_backups

Falta preencher os campos BACKUP_ENDERECO, BACKUP_REGIAO, BACKUP_BALDE, BACKUP_ID e BACKUP_SEGREDO:

  nano producao/.env
FIM

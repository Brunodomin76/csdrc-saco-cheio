#!/usr/bin/env bash
# Roda dentro do contêiner de backup. Cópia do banco, cifrada antes de sair do servidor.
set -euo pipefail

# O rclone lê a configuração destas variáveis. "cofre" cifra e entrega para "destino", que é o armazenamento.
export RCLONE_CONFIG=/dev/null
export RCLONE_CONFIG_DESTINO_TYPE=s3 RCLONE_CONFIG_DESTINO_PROVIDER=Other RCLONE_CONFIG_DESTINO_NO_CHECK_BUCKET=true
export RCLONE_CONFIG_DESTINO_ENDPOINT=$BACKUP_ENDERECO RCLONE_CONFIG_DESTINO_REGION=$BACKUP_REGIAO
export RCLONE_CONFIG_DESTINO_ACCESS_KEY_ID=$BACKUP_ID RCLONE_CONFIG_DESTINO_SECRET_ACCESS_KEY=$BACKUP_SEGREDO
export RCLONE_CONFIG_COFRE_TYPE=crypt RCLONE_CONFIG_COFRE_REMOTE=destino:$BACKUP_BALDE
export RCLONE_CONFIG_COFRE_FILENAME_ENCRYPTION=off RCLONE_CONFIG_COFRE_DIRECTORY_NAME_ENCRYPTION=false
RCLONE_CONFIG_COFRE_PASSWORD=$(printf %s "$BACKUP_SENHA" | rclone obscure -)
export RCLONE_CONFIG_COFRE_PASSWORD

so_backups=(--include 'loja-*.dump')

agora() {
    local nome arquivo
    nome=loja-$(date -u +%Y-%m-%d-%H%M%S).dump
    arquivo=/tmp/$nome
    # O arquivo só existe aqui durante o envio.
    trap 'rm -f /tmp/loja-*.dump' EXIT
    pg_dump --format=custom --no-owner --no-acl --file="$arquivo"
    rclone copyto "$arquivo" "cofre:$nome"
    # Baixa de volta e compara: prova que o arquivo chegou e que abre com a senha guardada.
    rclone cat "cofre:$nome" | cmp - "$arquivo"
    # Só apaga os antigos depois de um envio que deu certo.
    rclone delete cofre: "${so_backups[@]}" --min-age 30d
    [ -z "${BACKUP_AVISO:-}" ] || rclone copyurl "$BACKUP_AVISO" /tmp/aviso || echo 'O backup deu certo, mas o aviso não foi enviado.' >&2
    echo "Backup guardado: $nome"
}

case "${1:-}" in
    agora) agora ;;
    agenda)
        while true; do
            proximo=$(date -d "today $BACKUP_HORA" +%s)
            [ "$proximo" -gt "$(date +%s)" ] || proximo=$(date -d "tomorrow $BACKUP_HORA" +%s)
            echo "Próximo backup: $(date -d "@$proximo" '+%d/%m/%Y %H:%M')"
            sleep $((proximo - $(date +%s)))
            until "$0" agora; do
                echo 'O backup falhou. Nova tentativa em 10 minutos.' >&2
                sleep 600
            done
        done
        ;;
    listar) rclone lsf cofre: "${so_backups[@]}" | sort ;;
    recente) rclone lsf cofre: "${so_backups[@]}" --max-age 26h | grep -q . ;;
    baixar) rclone cat "cofre:${2:?Diga o nome do backup}" ;;
    *) echo 'Use: agora, agenda, listar, recente ou baixar NOME' >&2; exit 1 ;;
esac

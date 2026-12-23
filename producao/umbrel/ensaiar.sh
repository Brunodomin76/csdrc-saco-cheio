#!/usr/bin/env bash
# Instala e reinicia o aplicativo como o Umbrel faria, numa pasta temporária. Roda no GitHub Actions.
# Espera as imagens "sistema" e "banco" da versão escrita no docker-compose.yml já construídas.
set -euo pipefail
cd "$(dirname "$0")/../.."

pasta=$(mktemp -d)
cp -R sacocheio-loja/. "$pasta"
find "$pasta" -name .gitkeep -delete
sudo chown -R 1000:1000 "$pasta/data"

# O que o umbrelOS informa ao aplicativo.
derive_entropy() { printf %s "$1" | openssl dgst -sha256 -hmac ensaio | sed 's/^.* //'; }
app_entropy_identifier=app-sacocheio-loja-seed
. "$pasta/exports.sh"
export APP_DATA_DIR=$pasta APP_PROXY_PORT=7480
APP_PASSWORD=$(derive_entropy "$app_entropy_identifier-APP_PASSWORD")
export APP_PASSWORD

# O umbrelOS atende o app_proxy por conta própria, dá nome aos contêineres e usa esta rede.
yq -i 'del(.services.app_proxy)' "$pasta/docker-compose.yml"
for s in sistema banco atualizacao exemplo; do
    s=$s yq -i '.services[strenv(s)].container_name = "sacocheio-loja_" + strenv(s) + "_1"' "$pasta/docker-compose.yml"
done
yq -i '.networks.default.ipam.config = [{"subnet": "10.21.0.0/16", "gateway": "10.21.0.1"}]' "$pasta/docker-compose.yml"

compor() { docker compose -p sacocheio-loja -f "$pasta/docker-compose.yml" "$@"; }
trap 'echo "== O ensaio falhou. Registros:"; compor ps -a; compor logs --no-color' ERR
conferir() { if [ "$2" = "$3" ]; then echo "ok: $1"; else echo "FALHOU: $1 (esperado: $2, veio: $3)"; return 1; fi; }
contar() { docker exec sacocheio-loja_banco_1 psql -U postgres -d loja -Atc "SELECT count(*) FROM $1"; }

ligar() {
    # Como o umbrelOS liga. Os dois que rodam e terminam não combinam com o --wait.
    compor up --detach
    docker wait sacocheio-loja_exemplo_1 > /dev/null
    docker logs sacocheio-loja_exemplo_1
    for _ in $(seq 60); do
        [ "$(docker inspect -f "{{.State.Health.Status}}" sacocheio-loja_sistema_1)" = healthy ] && break
        sleep 2
    done
    conferir "sistema saudável" healthy "$(docker inspect -f "{{.State.Health.Status}}" sacocheio-loja_sistema_1)"
    endereco=$(docker inspect -f '{{range .NetworkSettings.Networks}}{{.IPAddress}}{{end}}' sacocheio-loja_sistema_1)
    base=http://$endereco:8080
    https=(-H 'X-Forwarded-For: 127.0.0.1' -H 'X-Forwarded-Proto: https' -H 'Host: umbrel.local:7480')
}

entrar() {
    # O cookie só viaja por HTTPS, então o curl não o guarda sozinho: aqui ele é levado à mão.
    local pagina cookies token
    pagina=$(curl -sS -D "$pasta/cabecalhos" "${https[@]}" "$base/entrar")
    cookies=$(grep -i '^set-cookie:' "$pasta/cabecalhos" | sed -E 's/^[^:]*: *([^;]*).*/\1/' | tr -d '\r' | paste -sd';')
    token=$(grep -oP '__RequestVerificationToken"[^>]*value="\K[^"]+' <<< "$pagina" | head -1)
    curl -sS -o /dev/null -D "$pasta/resposta" -w '%{http_code}' "${https[@]}" -H "Cookie: $cookies" \
        --data-urlencode "Usuario=balcao.exemplo" --data-urlencode "Senha=$1" \
        --data-urlencode "__RequestVerificationToken=$token" "$base/entrar"
}

echo '== Instalando'
ligar
conferir 'sistema e banco respondem' Healthy "$(curl -sS "${https[@]}" "$base/saude")"
conferir "aviso de ambiente de teste" 1 "$(curl -sS "${https[@]}" "$base/entrar" | grep -c "Ambiente de teste")"
conferir 'http leva para https' https://umbrel.local:7480/entrar \
    "$(curl -sS -o /dev/null -w '%{redirect_url}' -H 'Host: umbrel.local:7480' "$base/entrar")"
conferir 'pessoas de exemplo' 3 "$(contar usuario)"
conferir 'entra com a senha do Umbrel' 302 "$(entrar "$APP_PASSWORD")"
grep -qi '^set-cookie: loja=.*secure' "$pasta/resposta"
conferir 'recusa senha errada' 200 "$(entrar senha-errada-de-teste)"
produtos=$(contar produto)
[ "$produtos" -gt 0 ]

echo '== Desligando e ligando de novo'
compor down
ligar
conferir 'pessoas continuam' 3 "$(contar usuario)"
conferir 'produtos continuam' "$produtos" "$(contar produto)"
conferir 'ainda entra' 302 "$(entrar "$APP_PASSWORD")"
compor down
echo '== Ensaio aprovado'

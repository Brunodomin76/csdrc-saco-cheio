# O PostgreSQL com os scripts de producao/banco dentro. O Umbrel não atualiza arquivos soltos, só imagens.
FROM postgres:18
COPY banco/usuarios.sql /docker-entrypoint-initdb.d/
COPY banco/migracoes.sql banco/permissoes.sql /sql/
COPY --chmod=755 umbrel/atualizar-banco.sh /usr/local/bin/atualizar-banco

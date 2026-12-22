-- Roda uma vez, sozinho, quando o banco nasce. As senhas vêm do arquivo .env.
\set ON_ERROR_STOP on
\getenv senha_app SENHA_APP
\getenv senha_backup SENHA_BACKUP

-- Dono das tabelas. Só as migrações agem como ele, e ninguém entra com esse nome.
CREATE ROLE loja_dono NOLOGIN;
-- O sistema: lê e grava, mas não muda nem apaga tabelas.
CREATE ROLE loja_app LOGIN PASSWORD :'senha_app';
-- O backup: só lê.
CREATE ROLE loja_backup LOGIN PASSWORD :'senha_backup';
GRANT pg_read_all_data TO loja_backup;

ALTER DATABASE loja OWNER TO loja_dono;

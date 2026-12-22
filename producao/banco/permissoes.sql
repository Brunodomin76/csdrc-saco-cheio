-- Roda depois de toda migração e de toda restauração. Pode repetir à vontade.
\set ON_ERROR_STOP on
BEGIN;

SELECT format('REVOKE ALL ON DATABASE %I FROM PUBLIC', current_database()),
       format('GRANT CONNECT ON DATABASE %I TO loja_app, loja_backup', current_database()) \gexec

REVOKE ALL ON ALL TABLES IN SCHEMA public FROM loja_app;
GRANT USAGE ON SCHEMA public TO loja_app;
GRANT SELECT, INSERT, UPDATE ON ALL TABLES IN SCHEMA public TO loja_app;
GRANT USAGE ON ALL SEQUENCES IN SCHEMA public TO loja_app;

-- A auditoria não se corrige, e a lista de migrações é só do dono.
REVOKE UPDATE ON auditoria FROM loja_app;
REVOKE INSERT, UPDATE ON "__EFMigrationsHistory" FROM loja_app;

-- O sistema desativa, não apaga. A exceção é o login: trocar o cargo e refazer a segunda etapa removem linhas.
-- Se uma mudança passar a apagar linhas de outra tabela, inclua a tabela aqui; senão, só falha em produção.
GRANT DELETE ON "AspNetUserRoles", "AspNetUserTokens" TO loja_app;

COMMIT;

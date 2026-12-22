-- Para comparar um banco restaurado com o original.
SELECT current_database() AS banco,
       (SELECT count(*) FROM venda) AS vendas,
       (SELECT coalesce(sum(total), 0) FROM venda WHERE estornada_em IS NULL) AS vendido,
       (SELECT coalesce(sum(saldo), 0) FROM lote) AS estoque,
       (SELECT coalesce(sum(valor), 0) FROM conta WHERE quitada_em IS NULL AND cancelada_em IS NULL) AS contas_abertas,
       (SELECT count(*) FROM cliente) AS clientes,
       (SELECT count(*) FROM auditoria) AS historico,
       (SELECT to_char(max(criada_em) AT TIME ZONE 'America/Sao_Paulo', 'DD/MM/YYYY HH24:MI') FROM venda) AS ultima_venda;

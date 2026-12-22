# Saco Cheio

Sistema web de gestão para loja de ração: estoque por lote e validade, vendas a granel, clientes e pets, entregas, caixa e financeiro.

**Situação:** em desenvolvimento. Por enquanto há o protótipo e a especificação; o sistema ainda não foi construído.

## O que há aqui

- [`prototipo/index.html`](prototipo/index.html): protótipo navegável. Baixe e abra no navegador. Loja, pessoas, marcas e valores são fictícios, e nada fica salvo.
- [`IMPLEMENTACAO.md`](IMPLEMENTACAO.md): regras, banco de dados, permissões, segurança, casos de teste e os prompts de cada etapa.

## Tecnologia

C# com ASP.NET Core (Razor Pages) no .NET 10, Entity Framework Core e PostgreSQL 18.

## Como começar

1. Instale o SDK do .NET 10 e o PostgreSQL 18.
2. Crie dois bancos vazios: `loja_dev` e `loja_teste`.
3. Siga a etapa 1 em `IMPLEMENTACAO.md`.

Senhas e chaves nunca entram no repositório: use `dotnet user-secrets` no desenvolvimento e variáveis de ambiente em produção.

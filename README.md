# Saco Cheio

Sistema web de gestão para loja de ração: estoque por lote e validade, vendas a granel, clientes e pets, entregas, caixa e financeiro.

**Situação:** em desenvolvimento. Prontas: a etapa 1 (login, cargos, segunda etapa, usuários, configurações da loja e auditoria), a etapa 2 (produtos, lotes, entradas, baixas e abertura de saco), a etapa 3 (vendas em dinheiro, Pix e cartão, estorno e caixa), a etapa 4 (clientes, pets, avisos de recompra, fiado e entregas) e a etapa 5 (início, financeiro e histórico). Os arquivos para publicar na internet também estão prontos (etapa 6), mas o sistema ainda não foi publicado.

## O que há aqui

- [`GUIA.md`](GUIA.md): **comece aqui.** Como rodar em casa, o que fazer se der erro, decisões e o que falta.
- `src/LojaRacao.Web/`: o sistema.
- `testes/LojaRacao.Testes/`: testes automáticos, sobre um PostgreSQL real.
- [`producao/`](producao/README.md): como publicar, atualizar, fazer backup e restaurar.
- [`producao/umbrel/`](producao/umbrel/README.md): o ambiente de teste no Umbrel e como trabalhar em dois.
- [`prototipo/index.html`](prototipo/index.html): protótipo navegável. Baixe e abra no navegador. Loja, pessoas, marcas e valores são fictícios, e nada fica salvo.
- [`IMPLEMENTACAO.md`](IMPLEMENTACAO.md): regras, banco de dados, permissões, segurança, casos de teste e os prompts de cada etapa.

## Tecnologia

C# com ASP.NET Core (Razor Pages) no .NET 10, Entity Framework Core e PostgreSQL 18.

## Abrir no Windows com dois cliques

Abra o `rodar.cmd`. Ele oferece instalar o que faltar (SDK do .NET 10 e PostgreSQL 18), cria os bancos e as tabelas, carrega a loja de exemplo e abre o navegador. Na primeira vez, pede a senha do PostgreSQL e que você crie a senha de entrada. Rodar de novo só faz o que faltar.

- **Com Docker:** não é necessário. Se o Docker Desktop estiver aberto e o PostgreSQL 18 não estiver instalado, o banco fica nele.
- **Testes:** abra o `testar.cmd`. Ele usa só o banco `loja_teste`, que é apagado a cada vez. Com o banco no Docker, defina antes a conexão `LojaTeste`, como em "Como começar".
- **Outra porta:** se o PostgreSQL não usar a 5432, rode `rodar.cmd -Porta 5433` na primeira vez.

## Como começar

1. Instale o SDK do .NET 10 e o PostgreSQL 18.
2. Crie dois bancos vazios: `loja_dev` e `loja_teste`. **Os testes apagam tudo o que houver no `loja_teste`.**
3. Informe as conexões. Elas ficam fora do repositório:

   ```bash
   dotnet user-secrets --project src/LojaRacao.Web set "ConnectionStrings:Loja" "Host=localhost;Database=loja_dev;Username=USUARIO;Password=SENHA"
   ```

   ```bash
   dotnet user-secrets --project src/LojaRacao.Web set "ConnectionStrings:LojaTeste" "Host=localhost;Database=loja_teste;Username=USUARIO;Password=SENHA"
   ```

4. Crie as tabelas:

   ```bash
   dotnet tool restore
   ```

   ```bash
   dotnet ef database update --project src/LojaRacao.Web
   ```

5. Crie a loja e a primeira pessoa da Gerência. O comando pergunta os nomes e a senha:

   ```bash
   dotnet run --project src/LojaRacao.Web -- criar-loja
   ```

   Ou carregue uma loja fictícia, com uma pessoa de cada cargo, produtos em estoque, clientes com pets, contas a pagar e 13 dias de vendas. Só funciona no ambiente Development, e rodar de novo acrescenta o que faltar:

   ```bash
   dotnet run --project src/LojaRacao.Web -- dados-ficticios
   ```

6. Confie no certificado de desenvolvimento e abra o sistema em <https://localhost:7443>:

   ```bash
   dotnet dev-certs https --trust
   ```

   ```bash
   dotnet run --project src/LojaRacao.Web
   ```

A Gerência precisa de um aplicativo autenticador no celular: o primeiro login leva direto para a configuração.

## Testes

```bash
dotnet test
```

## Configuração

| Chave | Para que serve |
| --- | --- |
| `ConnectionStrings:Loja` | Banco do sistema |
| `ConnectionStrings:LojaTeste` | Banco dos testes. Precisa se chamar `loja_teste` |
| `Acesso:TentativasPorMinuto` | Envios aceitos em `/entrar` por endereço a cada minuto. Padrão: 10 |
| `Chaves:Pasta` | Pasta das chaves que mantêm o login depois de reiniciar. Obrigatória em produção |
| `Proxy:Enderecos` | IPs do proxy cujos cabeçalhos são aceitos. Vazio quando não há proxy |

Senhas e chaves nunca entram no repositório: use `dotnet user-secrets` no desenvolvimento e variáveis de ambiente em produção (`ConnectionStrings__Loja`).

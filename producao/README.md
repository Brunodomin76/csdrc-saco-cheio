# Publicar e restaurar

Tudo roda num servidor Linux só: o sistema, o banco, o HTTPS e o backup diário. Os comandos abaixo são digitados dentro do servidor.

## O que você precisa contratar

- **Um servidor (VPS)** com Ubuntu 24.04, 2 GB de memória e 20 GB de disco ou mais.
- **Um domínio.** Crie um registro do tipo A, como `sistema.sualoja.com.br`, com o IP do servidor. Não crie registro AAAA: com ele, o limite de tentativas de login trata muita gente como um endereço só.
- **Um armazenamento compatível com S3** para os backups, em outra empresa que não a do servidor. Crie um balde (bucket) privado e uma chave que leia, grave e apague só nele.

No firewall do servidor, abra só as portas 22, 80 e 443.

## Publicar pela primeira vez

1. Entre no servidor e instale o Docker:

   ```bash
   curl -fsSL https://get.docker.com | sudo sh
   ```

   ```bash
   sudo usermod -aG docker $USER
   ```

   Saia do servidor e entre de novo, para a permissão valer.

2. Baixe o sistema:

   ```bash
   git clone https://github.com/brunodomin76/csdrc-saco-cheio.git
   ```

   ```bash
   cd csdrc-saco-cheio
   ```

3. Crie a configuração. O comando pergunta o domínio, sorteia as senhas e mostra a senha dos backups. **Guarde essa senha fora do servidor: sem ela, nenhum backup abre.**

   ```bash
   ./producao/preparar.sh
   ```

4. Preencha os campos `BACKUP_` com os dados do armazenamento. Para salvar no nano, use Ctrl+O, Enter e Ctrl+X:

   ```bash
   nano producao/.env
   ```

5. Publique. Na primeira vez, leva alguns minutos:

   ```bash
   ./producao/publicar.sh
   ```

6. Crie a loja e a primeira pessoa da Gerência:

   ```bash
   docker compose -f producao/compose.yml run --rm sistema criar-loja
   ```

7. Abra o seu domínio no navegador, entre e configure a segunda etapa no celular. O certificado HTTPS pode levar um minuto.

Antes do uso real, faça o ensaio de restauração abaixo.

## Atualizar

Uma vez por mês, e quando houver versão nova. O comando faz um backup antes, atualiza o banco e só então troca a versão. O sistema fica fora do ar por alguns segundos:

```bash
git pull
```

```bash
./producao/publicar.sh
```

O `publicar.sh` também busca as correções do .NET, do PostgreSQL 18 e do Caddy. As mudanças do banco ficam em [`banco/migracoes.sql`](banco/migracoes.sql), para revisão antes de publicar.

Para atualizar o próprio servidor:

```bash
sudo apt update && sudo apt upgrade
```

## Acompanhar

- `https://SEU-DOMINIO/saude` responde `Healthy` quando o sistema e o banco estão bem. Cadastre esse endereço num serviço de monitoramento, para ser avisado quando cair.
- O backup roda todo dia às 3h10 e guarda 30 dias. Se faltar um backup recente, o serviço `backup` aparece como `unhealthy` aqui:

  ```bash
  docker compose -f producao/compose.yml ps
  ```

- Para ser avisado quando o backup falhar, crie num serviço de monitoramento um endereço que espere uma visita por dia e coloque em `BACKUP_AVISO`, no `.env`. Depois, rode o `publicar.sh`.
- Quando alguém passar um código de erro, procure por ele nos registros:

  ```bash
  docker compose -f producao/compose.yml logs sistema
  ```

## Ensaiar a restauração

Faça antes do uso real e a cada três meses. O ensaio usa um banco à parte e não toca no que está em uso.

1. Veja os backups guardados:

   ```bash
   ./producao/restaurar.sh
   ```

2. Restaure o mais recente, trocando o nome. No fim, aparecem os totais do ensaio e os do banco em uso, para comparar. Vendas feitas depois do backup explicam a diferença:

   ```bash
   ./producao/restaurar.sh loja-2026-01-31-061000.dump
   ```

3. Apague o banco do ensaio:

   ```bash
   docker compose -f producao/compose.yml exec banco dropdb -U postgres loja_ensaio
   ```

## Restaurar de verdade

O que foi registrado depois do backup se perde. Com o backup diário, isso pode ser até um dia de vendas.

**O servidor continua funcionando, mas os dados estragaram.** O banco com problema é guardado com outro nome:

```bash
docker compose -f producao/compose.yml stop sistema backup
```

```bash
docker compose -f producao/compose.yml exec banco psql -U postgres -c 'ALTER DATABASE loja RENAME TO loja_com_problema'
```

```bash
./producao/restaurar.sh loja-2026-01-31-061000.dump loja
```

```bash
./producao/publicar.sh
```

**O servidor se perdeu.** Num servidor novo:

1. Siga os passos 1 a 4 de "Publicar pela primeira vez". No `.env`, use os mesmos dados do armazenamento e troque `BACKUP_SENHA` pela senha que você guardou.
2. Rode `./producao/restaurar.sh loja-2026-01-31-061000.dump loja`, com o nome do backup mais recente.
3. Rode `./producao/publicar.sh` e aponte o domínio para o IP novo.

As senhas e a segunda etapa das pessoas continuam valendo. Todos só precisam entrar de novo.

## Cuidados

- O arquivo `producao/.env` tem todas as senhas. Não envie por mensagem nem coloque no Git.
- **Não use `docker compose down -v`:** o `-v` apaga o banco.
- Não troque a versão principal do PostgreSQL só mudando o número no `compose.yml`: ela exige um backup e uma restauração.

## Para quem altera o código

Depois de criar uma migração, gere de novo o script de produção. Um teste avisa se ele ficar para trás:

```bash
dotnet ef migrations script --idempotent --project src/LojaRacao.Web -o producao/banco/migracoes.sql
```

O sistema entra no banco como `loja_app`, que só apaga linhas das tabelas de login. Se uma mudança precisar apagar de outra tabela, inclua a tabela em [`banco/permissoes.sql`](banco/permissoes.sql).

Todo mês, confira falhas conhecidas nos pacotes:

```bash
dotnet list package --vulnerable --include-transitive
```

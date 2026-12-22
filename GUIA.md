# Guia do Saco Cheio: rodar em casa e tudo o que foi combinado

Escrito em 22/12/2026, para funcionar sem a conversa que deu origem ao projeto. Este arquivo está num repositório público: não escreva aqui senhas nem dados de clientes.

- **Código:** <https://github.com/brunodomin76/csdrc-saco-cheio>, branch `main`
- **Regras completas do sistema:** [`IMPLEMENTACAO.md`](IMPLEMENTACAO.md)
- **Publicar na internet:** [`producao/README.md`](producao/README.md)
- **Ambiente de teste no Umbrel e trabalho em dois:** [`producao/umbrel/README.md`](producao/umbrel/README.md)

## 1. Situação

| Item | Situação |
| --- | --- |
| As seis etapas do `IMPLEMENTACAO.md` | Prontas, na `main` |
| Cancelamento de conta a pagar (extra) | Pronto |
| Abrir no Windows com dois cliques, sem Docker | Pronto. **A versão atual ainda não foi testada num Windows de verdade**, só simulada em Linux |
| Testes automáticos | 219, todos passando |
| Publicação na internet | Arquivos e guia prontos. **Nada foi publicado** |

## 2. Rodar em casa

Precisa de Windows 10 ou 11 e internet na primeira vez. **Não precisa de Docker.**

### Baixar

Abra o **PowerShell** pelo menu Iniciar, cole o bloco inteiro e aperte Enter. Ele baixa o sistema para `Documentos\Loja de Racao` e abre a pasta:

```powershell
& {
  $ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'
  $pasta = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'Loja de Racao'
  $sistema = Join-Path $pasta 'csdrc-saco-cheio-main'
  $zip = Join-Path $env:TEMP 'saco-cheio.zip'
  New-Item -ItemType Directory -Force $pasta | Out-Null
  Invoke-WebRequest -UseBasicParsing 'https://github.com/brunodomin76/csdrc-saco-cheio/archive/refs/heads/main.zip' -OutFile $zip
  if (Test-Path $sistema) { Rename-Item $sistema ('versao-anterior-' + (Get-Date -Format 'yyyyMMdd-HHmmss')) }
  Expand-Archive $zip $pasta
  Remove-Item $zip
  explorer.exe $sistema
}
```

Para usar outra pasta, troque a linha `$pasta = ...` por `$pasta = 'C:\caminho\da\pasta'`.

Se preferir baixar pelo navegador, use [este ZIP](https://github.com/brunodomin76/csdrc-saco-cheio/archive/refs/heads/main.zip), clique nele com o botão direito e escolha **Extrair tudo**. Não abra o `rodar.cmd` de dentro do ZIP.

### Abrir pela primeira vez

1. Dê dois cliques em **`rodar.cmd`**. Se o Windows mostrar um aviso de proteção, clique em **Mais informações** e em **Executar assim mesmo**.
2. Se faltar o **.NET 10**, ele pergunta se pode instalar. Digite `S` e Enter.
3. Se faltar o **PostgreSQL 18**, também. O instalador dele abre em outra janela:
   - vá avançando com as opções que já vêm marcadas, e deixe a porta 5432;
   - crie uma senha quando ele pedir. **Esta é a senha 1, a do banco. Anote;**
   - no fim, desmarque o Stack Builder: não é necessário.
4. De volta à janela preta, digite a **senha 1**. Nada aparece enquanto você digita, ou aparecem asteriscos.
5. Espere alguns minutos. Um `fail` sobre `__EFMigrationsHistory` é normal nesta hora.
6. Crie a **senha 2, a de entrar no sistema**, com pelo menos 12 caracteres, e repita. Ela vale para as três pessoas de exemplo.
7. Se o Windows perguntar se confia no certificado, responda **Sim**.
8. O navegador abre em <https://localhost:7443>. Se não abrir, digite esse endereço.

Deixe a janela preta aberta enquanto usa o sistema. Para parar, aperte Ctrl+C nela.

### Abrir de novo

Dois cliques no `rodar.cmd`. Ele não pergunta nada e abre em segundos.

### Atualizar

Feche o sistema, rode de novo o bloco de baixar e abra o `rodar.cmd` da pasta nova. Os dados e as senhas continuam, porque ficam fora da pasta. A versão antiga é guardada como `versao-anterior-...` e pode ser apagada quando a nova estiver funcionando.

### Rodar os testes

Dois cliques no `testar.cmd`. Ele usa só o banco `loja_teste`, que é apagado a cada vez, e não toca nos seus dados.

### Cada computador tem os próprios dados

O banco fica no computador em que o sistema roda. O que você cadastrar em casa não aparece no trabalho, nem o contrário. Dados em comum só depois de publicar.

## 3. Entrar e experimentar

| Usuário | Cargo | O que vê |
| --- | --- | --- |
| `balcao.exemplo` | Balcão | Vendas, estoque, clientes, entregas e caixa. **Comece por este** |
| `entregador.exemplo` | Entregador | Só as entregas |
| `gerencia.exemplo` | Gerência | Tudo. No primeiro acesso, pede para configurar um aplicativo autenticador no celular, como o Google Authenticator. Guarde os códigos de recuperação |

Loja, pessoas, marcas e valores são inventados. Um passeio de dez minutos:

1. Com o Balcão, abra o **Caixa** e informe o troco inicial. Sem caixa aberto não há venda.
2. Em **Vender**, venda um produto por unidade e um a granel, digitando o peso ou o valor.
3. Venda no **fiado** para um cliente com limite, como Marta Queiroz, e marque a entrega.
4. Em **Entregas**, passe por "em rota" e "entregue".
5. Em **Clientes**, receba o fiado e veja a lista de avisos de ração acabando.
6. Em **Estoque**, registre uma entrada, dê baixa no lote vencido e abra um saco para granel.
7. Com a Gerência, veja o **Financeiro**, cancele uma conta a pagar, estorne uma venda e procure tudo isso no **Histórico**.
8. Feche o **Caixa** informando o dinheiro contado.

## 4. Se algo der errado

| O que aparece | O que fazer |
| --- | --- |
| "Não consegui entrar no PostgreSQL" | Confira a senha 1. Se estiver certa, abra **Serviços** no menu Iniciar, procure `postgresql-x64-18` e clique em **Iniciar** |
| O `winget` não existe ou não acha o PostgreSQL | Instale à mão o [SDK do .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0) e o [PostgreSQL 18](https://www.postgresql.org/download/windows/) e abra o `rodar.cmd` de novo |
| "O SDK foi instalado. Feche esta janela e rode de novo" | É só fazer isso |
| O PostgreSQL usa outra porta | No terminal, dentro da pasta: `.\rodar.cmd -Porta 5433` |
| "Da última vez, o banco ficou no Docker" | `S` passa para o PostgreSQL e começa com a loja de exemplo. `N` mantém os dados antigos, mas exige abrir o Docker |
| "O sistema não compilou" | Provavelmente ele já está aberto em outra janela. Feche-a |
| O navegador diz que a conexão não é particular | Feche o navegador inteiro e abra de novo. Se continuar, rode `dotnet dev-certs https --trust` |
| Alguém esqueceu a senha ou perdeu o celular | A Gerência resolve em **Usuários**: define outra senha ou desliga a segunda etapa. Se quem perdeu o celular é a única pessoa da Gerência, use um código de recuperação |
| Cinco senhas erradas | O acesso fica bloqueado por 15 minutos |

**Esqueci a senha 2, ou quero começar do zero.** Feche o sistema e apague o banco. Isso apaga tudo o que foi cadastrado **neste computador**. O comando pede a senha 1; depois, abra o `rodar.cmd`:

```powershell
& "$env:ProgramFiles\PostgreSQL\18\bin\dropdb.exe" -h localhost -U postgres loja_dev
```

**Troquei a senha 1.** Dentro da pasta do sistema, apague a conexão guardada. O `rodar.cmd` pergunta a senha de novo:

```powershell
dotnet user-secrets --project src/LojaRacao.Web remove "ConnectionStrings:Loja"
```

Para pedir ajuda, copie o texto da janela preta. Nunca mande as senhas.

## 5. O que o sistema faz

- **Início:** vendas do dia, média por venda, dinheiro no caixa e o que precisa de atenção. A Gerência vê também as vendas de 14 dias.
- **Vender:** por unidade ou a granel, com desconto, cliente, entrega e pagamento em dinheiro, Pix, cartão ou fiado. O comprovante sai "sem valor fiscal".
- **Estoque:** por lote e validade. Vende primeiro o que vence antes.
- **Clientes:** contato, pets, previsão de fim da ração, fiado e mensagem pronta para copiar. O envio não é automático.
- **Entregas:** separar, em rota, entregue.
- **Caixa:** abertura, retirada e fechamento com diferença.
- **Financeiro:** margem bruta, perdas, contas a pagar e a receber, margem por produto.
- **Histórico:** quem fez o quê, quando e por quê.
- **Usuários e Configurações:** cargos, desconto máximo, prazo do fiado e fuso.

### Quem pode o quê

| Ação | Gerência | Balcão | Entregador |
| --- | --- | --- | --- |
| Vender e cuidar do caixa | Sim | Sim | Não |
| Desconto acima do limite e estorno | Sim | Não | Não |
| Entrada, baixa e abrir saco | Sim | Sim | Não |
| Cadastrar produto e preço | Sim | Não | Não |
| Ver custo e margem | Sim | Só o custo que digita na entrada | Não |
| Clientes, pets e receber fiado | Sim | Sim | Não |
| Mudar o limite de fiado | Sim | Não | Não |
| Entregas | Sim | Sim | Sim |
| Financeiro, Histórico, Usuários e Configurações | Sim | Não | Não |

## 6. Decisões tomadas

Respondidas por você:

- **A validade é obrigatória para todo produto**, mesmo coleira. Use uma data distante nesses casos.
- **O Balcão pode receber fiado.** Mudar o limite continua só com a Gerência.
- **Cada um trabalha na própria branch, e a `main` recebe por pull request.** Antes, o trabalho era direto na `main`; mudou porque agora ela vai para o Umbrel de teste.
- **O sistema precisa rodar sem Docker.** Por isso o commit da branch `dev-luan`, de `pelezinho1023`, entrou na `main`, com correções.

Tomadas durante o desenvolvimento. Se alguma não servir, é só pedir a mudança:

- Venda no fiado conta no dia da venda; receber depois não conta de novo.
- Venda estornada deixa de contar no dia em que foi feita, então o total de um dia passado pode diminuir.
- Início e Financeiro mostram sempre os últimos 14 dias. Não há fechamento por mês.
- Margem bruta é venda menos custo dos itens. Não desconta aluguel, salários, impostos nem perdas.
- Pagar uma conta não mexe no caixa. Se saiu dinheiro da gaveta, registre também a retirada.
- Conta a pagar só é cancelada antes de paga, com justificativa. Não há edição: cancele e lance de novo. O estoque não muda.
- Fiado só é cancelado pelo estorno da venda.
- A entrada de estoque já vem marcada para criar a conta a pagar; desmarque se não quiser.
- O Balcão vê as últimas vendas no lugar do gráfico de 14 dias.
- O Histórico aponta para o cadastro do cliente, sem mostrar nome, telefone nem endereço.

## 7. Como foi feito

| Etapa | Conteúdo |
| --- | --- |
| 1 | Login, cargos, segunda etapa, usuários, configurações e histórico interno |
| 2 | Produtos, lotes, entradas, baixas e abertura de saco |
| 3 | Vendas em dinheiro, Pix e cartão, estorno e caixa |
| 4 | Clientes, pets, avisos de recompra, fiado e entregas |
| 5 | Início, Financeiro e Histórico |
| 6 | Arquivos de publicação, backup cifrado, restauração e página `/saude` |
| Extras | `rodar.cmd`, `testar.cmd` e cancelamento de conta a pagar |

Tecnologia: C# com ASP.NET Core (Razor Pages) no .NET 10, Entity Framework Core e PostgreSQL 18. O código fica em `src/LojaRacao.Web`, e os testes, em `testes/LojaRacao.Testes`.

O que foi conferido: os totais dos dados de exemplo batem com uma soma feita fora do sistema (R$ 14.367,75 vendidos, R$ 4.163,58 de margem e R$ 12,30 de perdas em 13 dias); o Balcão não recebe custo nem margem em nenhuma página; um backup restaurado num servidor novo mostra os mesmos totais; reiniciar não derruba o login.

O que **não** foi conferido: o `rodar.cmd` e o `testar.cmd` atuais num Windows real, um domínio com certificado HTTPS de verdade, um armazenamento de backup contratado e a instalação num servidor Ubuntu novo.

## 8. O que falta

1. Rodar no Windows e conferir se tudo abre.
2. Mostrar o sistema para a loja e aprovar.
3. Responder às perguntas:
   - Quantos produtos, clientes e usuários existem hoje?
   - Há planilha ou sistema de onde trazer os cadastros? **Hoje não há importação.** Se forem muitos produtos, vale fazer antes de publicar.
   - O limite de 5% de desconto e o prazo de 30 dias do fiado servem? Os dois mudam em Configurações.
   - Vende medicamentos ou outros produtos com controle próprio? O sistema não trata isso.
   - Quem cuida da hospedagem e do suporte?
   - Qual é o investimento e a data de início?
4. Contratar um servidor Ubuntu 24.04 com 2 GB de memória, um domínio e um armazenamento compatível com S3, e seguir o [guia de publicação](producao/README.md). A publicação usa Docker **no servidor**, não no seu computador.
5. Guardar a senha dos backups fora do servidor. Sem ela, nenhum backup abre.
6. Ensaiar a restauração antes de usar com dados reais.

Fora desta versão, por combinação: nota fiscal, integração com maquininha, balança ou banco, envio automático de mensagens, várias lojas numa tela, venda on-line e uso sem internet.

## 9. Continuar com o Claude em outra conversa

Abra uma conversa nova no Claude Code com o repositório `brunodomin76/csdrc-saco-cheio` e cole:

```text
Leia GUIA.md, IMPLEMENTACAO.md e README.md antes de começar. As seis etapas estão prontas.
Trabalhe numa branch nova e abra um pull request para a main. Responda em português, sem termos técnicos.
Siga as regras do "Prompt base" do IMPLEMENTACAO.md, rode todos os testes no fim e diga
o que não conseguiu conferir. Meu pedido: ...
```

Pedidos prováveis: importar produtos de uma planilha, fechamento por mês, editar conta a pagar, ou corrigir um erro do Windows (cole o texto da janela).

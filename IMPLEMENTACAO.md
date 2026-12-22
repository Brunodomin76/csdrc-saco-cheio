# Sistema para loja de ração: implementação

Uso interno. Este arquivo tem duas partes:

1. **Prompts** para colar no Claude Code (ou outro assistente), um por etapa.
2. **Especificação**, que os prompts mandam ler: regras, banco, páginas, permissões e testes.

Tecnologia: **C# com ASP.NET Core (Razor Pages) no .NET 10 e PostgreSQL 18**.

Referência visual e de comportamento: `prototipo/index.html`, nesta mesma pasta. Quando o protótipo e este arquivo divergirem, vale este arquivo. O que ainda depende da loja está na seção 12.

---

# Parte 1: prompts

## Antes de começar

Instale na máquina de desenvolvimento:

- **SDK do .NET 10.** O runtime sozinho não compila: `dotnet --list-sdks` precisa mostrar uma versão 10.
- **PostgreSQL 18**, com dois bancos vazios: `loja_dev` e `loja_teste`.
- **Git**, com o repositório privado.

## Como usar

1. Abra uma sessão na pasta do projeto, com este arquivo e a pasta `prototipo/` dentro.
2. Cole o **prompt base** e, logo abaixo, o prompt da etapa.
3. Confira o aceite da etapa, faça o commit e só então passe para a próxima, em sessão nova.

## Prompt base

```text
Você vai implementar um sistema de gestão para uma loja de ração, acessado pela internet, em
C# com ASP.NET Core Razor Pages, .NET 10, Entity Framework Core e PostgreSQL 18.

Leia IMPLEMENTACAO.md inteiro antes de escrever código e abra prototipo/index.html como
referência de telas, textos e fluxo. O protótipo guarda tudo na memória do navegador: use-o
para entender o comportamento, não copie a estrutura dele. Se os dois divergirem, vale o .md.

Regras de trabalho:
- Faça só a etapa pedida. Não adiante módulos seguintes nem inclua o que a seção 11 exclui.
- Dinheiro é decimal no C# e numeric(12,2) no banco. Peso é inteiro em gramas. Nunca use
  float ou double para esses valores.
- Toda regra da seção 4 é validada no servidor. A tela pode repetir a validação, nunca substituir.
- Toda operação que altera estoque, caixa ou contas roda numa única transação, com os bloqueios
  da seção 7, e grava auditoria na mesma transação.
- Toda página e todo handler conferem login e cargo no servidor, inclusive os que a tela esconde.
- Todo dado pertence a uma loja. A loja vem do usuário logado, nunca da URL nem do formulário.
- Consultas pelo EF Core ou SQL parametrizado (FromSql). Nunca monte SQL juntando textos.
- Não coloque senhas, chaves nem dados reais de clientes no código, nos testes ou no Git.
- Use os recursos do próprio framework antes de adicionar pacotes. Justifique cada pacote novo.
- Textos da interface em português do Brasil, curtos, dizendo o que fazer quando há erro.
- Se uma regra estiver ambígua ou depender da seção 12, pergunte antes de decidir.

Antes de codar, mostre um plano curto com os arquivos que vai criar.
Ao terminar, rode dotnet build e dotnet test, mostre o resultado real e diga o que não
conseguiu verificar.
```

## Etapa 1: base e acesso

```text
Implemente a etapa 1: solução, banco com migrações do EF Core, login com ASP.NET Core Identity,
cargos, verificação em duas etapas, auditoria e layout com o menu.
Siga as seções 2, 3, 6, 7, 8 e 9. Crie só as tabelas usadas nesta etapa.

Entregue também um comando para criar a loja e a primeira pessoa da Gerência, pedindo a senha
no terminal, e um comando que carrega dados fictícios só no ambiente Development.

Aceite: cada cargo vê só o próprio menu; abrir pela URL uma página sem permissão devolve 403;
a quinta senha errada bloqueia a conta pelo tempo da seção 8; o caso T17 da seção 10 passa.
```

## Etapa 2: produtos e estoque

```text
Implemente a etapa 2: produtos, lotes, entradas, baixas e abertura de saco.
Siga as regras E1 a E7 da seção 4 e os casos de teste T1 a T4 e T14 da seção 10.

Aceite: os testes passam e o saldo de cada lote é igual à soma dos seus movimentos.
```

## Etapa 3: vendas e caixa

```text
Implemente a etapa 3: tela de venda, venda a granel por peso ou valor, desconto, pagamentos em
dinheiro, Pix e cartão, estorno, abertura, retirada e fechamento do caixa.
Deixe Fiado e Na entrega fora da tela até a etapa 4.
Siga as regras V1 a V8 e C1 a C4 da seção 4 e os casos T5 a T9 e T15 da seção 10.

Aceite: os testes passam; duas vendas simultâneas do último item resultam em uma venda e um
erro claro; enviar a mesma venda duas vezes cria uma só.
```

## Etapa 4: clientes, fiado e entregas

```text
Implemente a etapa 4: clientes, pets, estimativa de recompra, aviso para copiar, fiado e
entregas. Ative Fiado e Na entrega na tela de venda.
Siga as regras F1 a F4, N1 a N3 e P1 a P3 da seção 4 e os casos T10 a T13 e T16 da seção 10.

Aceite: os testes passam; o Entregador conclui uma entrega pelo celular e o recebimento
aparece no caixa.
```

## Etapa 5: início e financeiro

```text
Implemente a etapa 5: contas a pagar e a receber, perdas, margem, tela Início e Histórico.
Siga as seções 5 e 7. Os números do Início e do Financeiro saem das mesmas consultas.

Aceite: os totais batem com a soma manual dos dados fictícios; o Balcão não recebe custo nem
margem em nenhuma resposta do servidor, nem escondidos no HTML.
```

## Etapa 6: produção

```text
Prepare a publicação: configuração por variáveis de ambiente, HTTPS, script SQL das migrações
para revisão, usuários separados no banco, backup diário fora do servidor, página /saude e um
guia curto de publicação e restauração. Siga a seção 8.

Não publique nada nem crie contas em serviços: entregue os arquivos e o passo a passo para eu
executar.

Aceite: um backup é restaurado num banco vazio e o sistema abre com os mesmos totais; reiniciar
o servidor não derruba o login de quem está usando.
```

## Prompt de revisão, para usar depois de cada etapa

```text
Revise a etapa recém-implementada comparando o código com IMPLEMENTACAO.md. Não altere nada.
Procure: regra validada só na tela, handler sem conferência de cargo, consulta que ignora o
filtro de loja (IgnoreQueryFilters ou SQL direto sem loja_id), valor em float ou double, operação
de estoque ou caixa fora de transação ou sem bloqueio, ação sem auditoria e caso de teste faltando.
Para cada problema, diga arquivo, linha, como reproduzir e a correção sugerida.
```

---

# Parte 2: especificação

## 1. Objetivo

Um sistema único, usado no navegador do computador e do celular. Cada venda baixa o estoque, entra no caixa e, quando for fiado, vira conta a receber, sem digitar duas vezes.

A primeira versão atende uma loja. O banco já separa os dados por loja, para crescer sem refazer as tabelas.

## 2. Tecnologia

| Parte | Escolha | Motivo |
| --- | --- | --- |
| Servidor | ASP.NET Core no .NET 10 (LTS) | Suporte da Microsoft até novembro de 2028 |
| Telas | Razor Pages, CSS do protótipo e JavaScript simples | Uma aplicação só, sem etapa de build de tela |
| Acesso ao banco | EF Core 10 com Npgsql | Migrações e consultas parametrizadas |
| Banco | PostgreSQL 18 | Gravações simultâneas, bloqueio por linha e várias lojas |
| Login | ASP.NET Core Identity | Senha, bloqueio, cargos e duas etapas já prontos |
| Testes | xUnit com PostgreSQL real | O banco em memória do EF não testa bloqueio nem restrições |

Mantenha os pacotes do EF Core e do Npgsql na mesma versão principal do .NET.

```text
src/LojaRacao.Web/
  Program.cs
  Dados/          contexto do EF, entidades, configurações e migrações
  Modulos/        Estoque/  Vendas/  Caixa/  Clientes/  Entregas/  Financeiro/
  Seguranca/      políticas de acesso, loja atual, auditoria
  Pages/          uma pasta por tela
  wwwroot/        css, js e fontes
testes/LojaRacao.Testes/
prototipo/
```

É um sistema único dividido em módulos, sem microsserviços. As regras ficam em classes de serviço dentro de `Modulos/`; as páginas só recebem os dados, chamam o serviço e mostram o resultado. Assim, as regras são testadas sem abrir o navegador.

## 3. Convenções

- **Dinheiro:** `decimal` no C#, `numeric(12,2)` no banco. Arredonde com `MidpointRounding.AwayFromZero`; o padrão do .NET arredonda diferente.
- **Quantidade:** inteiro. Produto `un` conta unidades; produto `kg` conta gramas.
- **Valor de linha a granel:** `Math.Round(gramas * preco / 1000m, 2, MidpointRounding.AwayFromZero)`, com preço por quilo.
- **Data e hora:** `DateTimeOffset` em UTC no C#, `timestamptz` no banco. "Hoje" segue o fuso cadastrado na loja.
- **Validade:** `DateOnly` no C#, `date` no banco. O lote pode ser vendido até o próprio dia da validade.
- **Relógio:** use `TimeProvider`, para os testes controlarem a data.
- **Entrada numérica:** cultura `pt-BR` fixa. Campos `type="text"` com `inputmode="decimal"`; `type="number"` envia ponto e quebra a leitura.
- **Exclusão:** produto, cliente e usuário são desativados, nunca apagados, se já tiverem movimento. Pedido de exclusão de dados pessoais: ver seção 8.

## 4. Regras de negócio

### Estoque

- **E1.** Saldo disponível é a soma dos lotes com quantidade maior que zero e não vencidos.
- **E2.** Toda saída por venda consome primeiro o lote que vence antes. Empate: o lote mais antigo.
- **E3.** Lote vencido não é vendido e aparece como pendência até receber baixa.
- **E4.** Baixa exige justificativa com pelo menos 10 caracteres. O custo do lote entra como perda.
- **E5.** Entrada exige quantidade, custo, lote e validade futura. O mesmo código de lote, no mesmo produto, não pode ter duas validades.
- **E6.** Abrir saco tira 1 unidade do saco fechado e soma o peso ao produto a granel ligado a ele, com o mesmo lote e validade. Custo por quilo: custo do saco dividido pelo peso, arredondado ao centavo.
- **E7.** Nenhum saldo de lote fica negativo. Todo saldo muda por um movimento registrado.

### Venda

- **V1.** Só há venda com caixa aberto.
- **V2.** Produto `un` aceita só quantidade inteira. A granel, a pessoa informa peso ou valor e o sistema calcula o outro.
- **V3.** O servidor recalcula preços, desconto e total. Valores enviados pela tela são ignorados.
- **V4.** Desconto vai de zero ao subtotal. Acima de 5% do subtotal, só a Gerência conclui. O limite fica na configuração da loja.
- **V5.** Preço e custo são copiados para o item da venda. Mudar o cadastro não altera vendas antigas.
- **V6.** O saldo é conferido de novo dentro da transação que grava a venda.
- **V7.** Cada tentativa leva uma chave única. Repetir o envio devolve a venda já criada.
- **V8.** Venda não é editada. A Gerência estorna uma única vez, com justificativa e caixa aberto: os itens voltam aos lotes de origem, o valor já recebido sai do caixa atual, o fiado em aberto é cancelado e a entrega é encerrada. O botão "Desfazer" do protótipo não existe no sistema real.

### Caixa

- **C1.** Existe no máximo um caixa aberto por loja.
- **C2.** Dinheiro esperado = troco inicial + entradas em dinheiro − retiradas − estornos em dinheiro.
- **C3.** Retirada exige motivo e não passa do dinheiro esperado.
- **C4.** O fechamento grava esperado, contado e diferença. Caixa fechado não reabre; abre-se outro.

### Fiado

- **F1.** Exige cliente com limite. Dívida em aberto mais a venda não pode passar do limite.
- **F2.** Gera conta a receber com vencimento em 30 dias, prazo configurável.
- **F3.** Ao receber, informa-se o meio. O valor entra no caixa aberto.
- **F4.** Venda no fiado conta como venda no dia da venda, e o recebimento não conta de novo.

### Entrega

- **N1.** Exige cliente com endereço. Passos: separar, em rota, entregue, sempre nessa ordem.
- **N2.** Pagamento na entrega só entra no caixa quando alguém confirma o recebimento e o meio.
- **N3.** O endereço é copiado para a entrega no momento da venda.

### Pets e recompra

- **P1.** Dias restantes = quantidade em gramas ÷ consumo diário, menos os dias desde a última compra, arredondado para baixo.
- **P2.** Ao vender a ração ligada a um pet do cliente, soma-se a sobra estimada à nova quantidade e a data passa para hoje.
- **P3.** Com 3 dias ou menos, o pet entra na lista de avisos. O sistema monta o texto e a pessoa copia; não há envio automático.

Atenção: o protótipo soma a compra inteira a cada pet quando dois pets do mesmo cliente comem a mesma ração. No sistema real, divida a quantidade em proporção ao consumo diário de cada um.

## 5. Telas

| Tela | Conteúdo principal |
| --- | --- |
| Início | Vendas do dia, valor médio por venda, dinheiro no caixa, pendências com atalho, vendas de 14 dias |
| Vender | Busca, categorias, produtos, carrinho, cliente, desconto, entrega, pagamento, total |
| Estoque | Saldo, mínimo, lotes por validade, entrada, baixa, abrir saco, cadastro |
| Clientes | Contato, pets, previsão de fim da ração, fiado, repetir compra, aviso |
| Entregas | Três colunas: separar, em rota, entregues hoje |
| Caixa | Esperado, totais por meio, movimento do dia, retirada, fechamento |
| Financeiro | Margem bruta, contas a pagar e a receber, perdas, margem por produto |
| Histórico | Quem, quando, o quê e justificativa, com filtro por pessoa e período |

Pendências do Início: lote vencido, lote que vence em até 15 dias, saldo abaixo do mínimo, entrega em aberto, pet com até 3 dias de ração, conta que vence em até 3 dias e fiado atrasado. As duas últimas só para a Gerência.

A venda conta no dia em que foi feita, também no fiado e no pagamento na entrega, e deixa de contar quando é estornada. O período do Início e do Financeiro são 14 dias, contando hoje.

Pagar uma conta não mexe no caixa. Quem paga com dinheiro da gaveta registra também a retirada.

Conta a pagar lançada errado é cancelada com justificativa, enquanto não for paga. O cancelamento não desfaz a entrada de estoque que criou a conta.

Margem bruta = vendas menos custo dos itens vendidos. Não desconta aluguel, salários, impostos nem perdas; a tela precisa dizer isso.

## 6. Permissões

| Ação | Gerência | Balcão | Entregador |
| --- | --- | --- | --- |
| Início | Sim | Sem dados financeiros | Não |
| Vender, abrir, retirar e fechar caixa | Sim | Sim | Não |
| Desconto acima do limite, estorno | Sim | Não | Não |
| Entrada, baixa, abrir saco | Sim | Sim | Não |
| Cadastrar e editar produto e preço | Sim | Não | Não |
| Ver custo e margem | Sim | Só o custo que digita na entrada | Não |
| Clientes e pets | Sim | Sim | Não |
| Mudar limite de fiado | Sim | Não | Não |
| Receber fiado | Sim | Sim | Não |
| Entregas | Sim | Sim | Sim |
| Financeiro, histórico, usuários, configuração da loja | Sim | Não | Não |

No protótipo, o Balcão consegue definir o limite de fiado ao cadastrar cliente e vê o custo do lote na baixa. No sistema real, siga a tabela.

## 7. Banco de dados

O esquema abaixo é a referência. Quem cria as tabelas são as migrações do EF Core, que devem chegar a este resultado. A tabela `usuario` é a do Identity (`IdentityUser<long>`) com os campos extras; as demais tabelas do Identity ficam com o padrão dele.

```sql
CREATE TABLE loja (
  id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY, nome text NOT NULL,
  fuso text NOT NULL DEFAULT 'America/Sao_Paulo',
  desconto_max_pct numeric(5,2) NOT NULL DEFAULT 5 CHECK (desconto_max_pct BETWEEN 0 AND 100),
  prazo_fiado_dias integer NOT NULL DEFAULT 30 CHECK (prazo_fiado_dias > 0)
);
CREATE TABLE usuario (                        -- resumo: o Identity cria as demais colunas
  id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY, loja_id bigint NOT NULL REFERENCES loja(id),
  nome text NOT NULL, ativo boolean NOT NULL DEFAULT true, UNIQUE (loja_id, id)
);
CREATE TABLE produto (
  id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY, loja_id bigint NOT NULL REFERENCES loja(id),
  nome text NOT NULL, categoria text NOT NULL,
  unidade text NOT NULL CHECK (unidade IN ('un','kg')),
  preco numeric(12,2) NOT NULL CHECK (preco > 0),
  minimo integer NOT NULL DEFAULT 0 CHECK (minimo >= 0),
  peso_g integer CHECK (peso_g > 0),          -- peso da embalagem, em produto 'un'
  granel_id bigint,                           -- destino ao abrir o saco
  ativo boolean NOT NULL DEFAULT true, UNIQUE (loja_id, id),
  FOREIGN KEY (loja_id, granel_id) REFERENCES produto (loja_id, id)
);
CREATE TABLE lote (
  id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY, loja_id bigint NOT NULL,
  produto_id bigint NOT NULL, codigo text NOT NULL, validade date NOT NULL,
  custo numeric(12,2) NOT NULL CHECK (custo >= 0),
  saldo integer NOT NULL CHECK (saldo >= 0), criado_em timestamptz NOT NULL DEFAULT now(),
  UNIQUE (loja_id, id), FOREIGN KEY (loja_id, produto_id) REFERENCES produto (loja_id, id)
);
CREATE INDEX lote_validade ON lote (loja_id, produto_id, validade, id) WHERE saldo > 0;
CREATE TABLE cliente (
  id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY, loja_id bigint NOT NULL REFERENCES loja(id),
  nome text NOT NULL, telefone text, endereco text,
  limite numeric(12,2) NOT NULL DEFAULT 0 CHECK (limite >= 0),
  ativo boolean NOT NULL DEFAULT true, UNIQUE (loja_id, id)
);
CREATE TABLE pet (
  id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY, loja_id bigint NOT NULL,
  cliente_id bigint NOT NULL, nome text NOT NULL, especie text NOT NULL, produto_id bigint,
  consumo_g_dia integer CHECK (consumo_g_dia > 0), ultima_compra date, ultima_qtd_g integer,
  FOREIGN KEY (loja_id, cliente_id) REFERENCES cliente (loja_id, id),
  FOREIGN KEY (loja_id, produto_id) REFERENCES produto (loja_id, id)
);
CREATE TABLE caixa (
  id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY, loja_id bigint NOT NULL REFERENCES loja(id),
  aberto_em timestamptz NOT NULL DEFAULT now(), aberto_por bigint NOT NULL,
  inicial numeric(12,2) NOT NULL CHECK (inicial >= 0),
  fechado_em timestamptz, fechado_por bigint, esperado numeric(12,2), contado numeric(12,2),
  UNIQUE (loja_id, id),
  FOREIGN KEY (loja_id, aberto_por) REFERENCES usuario (loja_id, id),
  FOREIGN KEY (loja_id, fechado_por) REFERENCES usuario (loja_id, id)
);
CREATE UNIQUE INDEX um_caixa_aberto ON caixa (loja_id) WHERE fechado_em IS NULL;
CREATE TABLE venda (
  id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY, loja_id bigint NOT NULL,
  chave uuid NOT NULL, criada_em timestamptz NOT NULL DEFAULT now(),
  usuario_id bigint NOT NULL, caixa_id bigint NOT NULL, cliente_id bigint,
  desconto numeric(12,2) NOT NULL DEFAULT 0 CHECK (desconto >= 0),
  total numeric(12,2) NOT NULL CHECK (total >= 0),
  pagamento text NOT NULL CHECK (pagamento IN ('dinheiro','pix','cartao','fiado','entrega')),
  estornada_em timestamptz, estorno_motivo text,
  UNIQUE (loja_id, id), UNIQUE (loja_id, chave),
  CHECK (pagamento NOT IN ('fiado','entrega') OR cliente_id IS NOT NULL),
  FOREIGN KEY (loja_id, usuario_id) REFERENCES usuario (loja_id, id),
  FOREIGN KEY (loja_id, caixa_id) REFERENCES caixa (loja_id, id),
  FOREIGN KEY (loja_id, cliente_id) REFERENCES cliente (loja_id, id)
);
CREATE INDEX venda_data ON venda (loja_id, criada_em);
CREATE TABLE venda_item (
  id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY, loja_id bigint NOT NULL,
  venda_id bigint NOT NULL, produto_id bigint NOT NULL,
  quantidade integer NOT NULL CHECK (quantidade > 0), preco numeric(12,2) NOT NULL,
  custo_total numeric(12,2) NOT NULL, total numeric(12,2) NOT NULL, UNIQUE (loja_id, id),
  FOREIGN KEY (loja_id, venda_id) REFERENCES venda (loja_id, id),
  FOREIGN KEY (loja_id, produto_id) REFERENCES produto (loja_id, id)
);
CREATE INDEX venda_item_venda ON venda_item (loja_id, venda_id);
CREATE TABLE estoque_mov (
  id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY, loja_id bigint NOT NULL,
  lote_id bigint NOT NULL,
  tipo text NOT NULL CHECK (tipo IN ('entrada','venda','baixa','abertura','estorno')),
  quantidade integer NOT NULL CHECK (quantidade <> 0),   -- positivo entra, negativo sai
  venda_item_id bigint, motivo text, usuario_id bigint NOT NULL,
  criado_em timestamptz NOT NULL DEFAULT now(),
  FOREIGN KEY (loja_id, lote_id) REFERENCES lote (loja_id, id),
  FOREIGN KEY (loja_id, venda_item_id) REFERENCES venda_item (loja_id, id),
  FOREIGN KEY (loja_id, usuario_id) REFERENCES usuario (loja_id, id)
);
CREATE INDEX estoque_mov_lote ON estoque_mov (loja_id, lote_id);
CREATE TABLE entrega (
  id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY, loja_id bigint NOT NULL,
  venda_id bigint NOT NULL, endereco text NOT NULL,
  status text NOT NULL CHECK (status IN ('separar','em_rota','entregue','cancelada')),
  saiu_em timestamptz, entregue_em timestamptz, UNIQUE (loja_id, venda_id),
  FOREIGN KEY (loja_id, venda_id) REFERENCES venda (loja_id, id)
);
CREATE TABLE conta (
  id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY, loja_id bigint NOT NULL REFERENCES loja(id),
  tipo text NOT NULL CHECK (tipo IN ('pagar','receber')),
  cliente_id bigint, fornecedor text, venda_id bigint, descricao text NOT NULL,
  valor numeric(12,2) NOT NULL CHECK (valor > 0), vencimento date NOT NULL,
  quitada_em timestamptz, cancelada_em timestamptz, UNIQUE (loja_id, id),
  FOREIGN KEY (loja_id, cliente_id) REFERENCES cliente (loja_id, id),
  FOREIGN KEY (loja_id, venda_id) REFERENCES venda (loja_id, id)
);
CREATE INDEX conta_aberta ON conta (loja_id, tipo, vencimento)
  WHERE quitada_em IS NULL AND cancelada_em IS NULL;
CREATE TABLE caixa_mov (
  id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY, loja_id bigint NOT NULL,
  caixa_id bigint NOT NULL, meio text NOT NULL CHECK (meio IN ('dinheiro','pix','cartao')),
  valor numeric(12,2) NOT NULL CHECK (valor <> 0),       -- negativo em retirada e estorno
  descricao text NOT NULL, venda_id bigint, conta_id bigint, usuario_id bigint NOT NULL,
  criado_em timestamptz NOT NULL DEFAULT now(),
  FOREIGN KEY (loja_id, caixa_id) REFERENCES caixa (loja_id, id),
  FOREIGN KEY (loja_id, venda_id) REFERENCES venda (loja_id, id),
  FOREIGN KEY (loja_id, conta_id) REFERENCES conta (loja_id, id),
  FOREIGN KEY (loja_id, usuario_id) REFERENCES usuario (loja_id, id)
);
CREATE INDEX caixa_mov_caixa ON caixa_mov (loja_id, caixa_id);
CREATE TABLE auditoria (
  id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY, loja_id bigint NOT NULL REFERENCES loja(id),
  criado_em timestamptz NOT NULL DEFAULT now(), usuario_id bigint,
  acao text NOT NULL, entidade text NOT NULL, entidade_id bigint,
  antes jsonb, depois jsonb, justificativa text,
  FOREIGN KEY (loja_id, usuario_id) REFERENCES usuario (loja_id, id)
);
CREATE INDEX auditoria_data ON auditoria (loja_id, criado_em DESC);
```

- O custo fica no lote. O custo do item vendido soma os lotes realmente consumidos.
- Duas compras do mesmo lote com custos diferentes viram dois registros em `lote`, com o mesmo código e a mesma validade.
- O número da venda mostrado na tela é o `id`. Pode haver saltos na sequência, e isso é normal: não o use como numeração fiscal.

### Separação por loja

- Toda tabela tem `loja_id`. As chaves estrangeiras levam a loja junto, então o banco recusa ligar dados de lojas diferentes.
- O contexto do EF aplica um filtro global por loja e preenche `loja_id` ao gravar. A loja vem do usuário logado.
- Registro de outra loja responde 404, não 403, para não revelar que existe.
- Antes de atender a segunda loja, ative também o Row-Level Security do PostgreSQL como segunda barreira.

### Transações e bloqueios

Duas pessoas podem vender o mesmo item no mesmo segundo. Cada operação abre uma transação e bloqueia as linhas sempre nesta ordem, para evitar travamento mútuo:

1. **Caixa aberto:** `FOR SHARE` em venda e recebimento; `FOR UPDATE` em retirada, estorno e fechamento.
2. **Cliente:** `FOR UPDATE` em toda venda com cliente, para duas vendas não passarem juntas do limite de fiado nem errarem a estimativa da ração.
3. **Venda, entrega ou conta:** `FOR UPDATE` antes de estornar, concluir ou quitar, para a ação não ocorrer duas vezes.
4. **Lotes:** `FOR UPDATE`, ordenados por produto, validade e `id`.

Entrada, abertura de saco e edição de produto bloqueiam também o produto, antes dos lotes e por `id`, com `FOR NO KEY UPDATE`. Assim, duas entradas simultâneas não criam o mesmo lote com validades diferentes, e a venda não espera por elas.

Só depois dos bloqueios o serviço lê saldos e valida as regras. Esses comandos usam `FromSql`, com `loja_id` no filtro.

- Erros `40P01` (travamento mútuo) e `40001` (serialização): repita a operação inteira até 3 vezes.
- Erro `23505` na chave da venda: devolva a venda já criada (regra V7).

### Páginas e ações

| Página | Ações (handlers POST) |
| --- | --- |
| `/entrar`, `/sair` | Login, segunda etapa e saída |
| `/` | Só leitura |
| `/vender` | Concluir venda |
| `/vendas/{id}` | Estornar |
| `/estoque` | Entrada, baixa, abrir saco, salvar produto |
| `/clientes` | Salvar cliente, salvar pet |
| `/entregas` | Saiu, concluir |
| `/caixa` | Abrir, retirar, fechar |
| `/financeiro` | Lançar conta, pagar, cancelar, receber |
| `/historico` | Só leitura |
| `/usuarios`, `/configuracoes` | Pessoas, cargos e regras da loja |
| `/saude` | Situação do servidor e do banco, sem dados da loja |

Depois de um POST com sucesso, redirecione, para que atualizar a página não repita a ação. A tela de venda pode enviar por `fetch`, com o token antifalsificação no cabeçalho.

## 8. Segurança e operação

### Acesso

- ASP.NET Core Identity com o hash de senha padrão dele. Não crie criptografia própria.
- Senha com pelo menos 12 caracteres. Bloqueio de 15 minutos depois de 5 erros seguidos.
- Verificação em duas etapas por aplicativo autenticador, obrigatória para a Gerência, com códigos de recuperação.
- Não há cadastro público: a Gerência cria os acessos.
- Trocar o cargo ou desativar alguém encerra as sessões da pessoa em até 5 minutos (`SecurityStampValidatorOptions`).
- Login exigido por padrão em todas as páginas (`FallbackPolicy`), com exceção de `/entrar` e `/saude`. Permissões da seção 6 viram políticas nomeadas, como `PodeEstornar`.

### Aplicação

- Cookie `HttpOnly`, `Secure` e `SameSite=Lax`. Token antifalsificação em todo POST.
- HTTPS obrigatório com HSTS e Content-Security-Policy sem script embutido na página.
- Limite de tentativas por endereço em `/entrar`, com o rate limiting do ASP.NET Core.
- Atrás de proxy, aceite cabeçalhos encaminhados só do endereço do proxy.
- Erros mostram um código para suporte, nunca o detalhe técnico. Logs sem senha, telefone nem endereço.

### Banco e publicação

- Dois usuários no PostgreSQL: um para migrações, dono das tabelas, e outro para a aplicação, só com leitura e gravação. Em `auditoria`, a aplicação só lê e insere.
- O banco não fica exposto à internet. Conexão com TLS quando estiver em outro servidor.
- Segredos em variáveis de ambiente; em desenvolvimento, `dotnet user-secrets`. Nunca em `appsettings.json`.
- As migrações rodam como passo da publicação, com backup antes, e não ao iniciar o site.
- Guarde as chaves do Data Protection em local persistente e protegido. Sem isso, cada reinício derruba os logins.
- Atualize .NET, PostgreSQL e pacotes todo mês. Confira falhas conhecidas com `dotnet list package --vulnerable --include-transitive`.

### Backup

- `pg_dump` diário, cifrado, fora do servidor, com 30 dias de retenção. Com só isso, uma falha pode custar até um dia de vendas.
- Se a hospedagem oferecer restauração por horário (PITR), ative para reduzir essa perda.
- Teste a restauração antes do uso real e a cada três meses.

### Dados pessoais

- Só nome, telefone, endereço e histórico necessário. Num pedido de exclusão, torne o cadastro anônimo e mantenha os valores das vendas. Confirme prazos de guarda com a contabilidade da loja.
- A auditoria não guarda nome, telefone nem endereço de cliente, só o número do cadastro: ela não pode ser apagada.
- O sistema não recebe nem guarda dados de cartão.

### Crescimento

- O site não guarda estado na memória, então pode rodar em mais de uma cópia atrás de um balanceador.
- Comece com um servidor. Antes de aumentar a estrutura, meça e corrija as consultas lentas.

## 9. Visual

- Azul `#17408b` no menu, amarelo `#f7c325` na ação principal e no item ativo, vermelho `#b3201d` só para problema.
- Títulos em Barlow Condensed, texto em Barlow, com as fontes em `wwwroot`.
- O CSS do protótipo vai para um arquivo próprio e os trechos repetidos viram parciais do Razor.
- Alvos de toque com 44 px, campos com letra de 16 px, foco visível.
- No celular, o menu vira uma linha rolável e as tabelas viram fichas. Nada rola para o lado além do menu.
- Nome "Armazém do Bicho", marcas, pessoas e valores do protótipo são fictícios: troque pelos da loja.

## 10. Casos de teste

| Caso | Situação | Resultado esperado |
| --- | --- | --- |
| T1 | Lotes A (vence antes, 4) e B (9); vende 5 | A fica com 0 e B com 8 |
| T2 | Lote venceu ontem | Fora do saldo e da venda. Vencendo hoje, ainda vende |
| T3 | Abre saco de 15 kg que custou R$ 94,00 | Menos 1 saco, mais 15.000 g no granel, custo de R$ 6,27/kg |
| T4 | Baixa com justificativa "curto" | Recusada, saldo igual |
| T5 | R$ 20,00 de ração a R$ 11,50/kg | 1.739 g, total de R$ 20,00 |
| T6 | Balcão dá desconto de 5% e depois de 5,01% | Primeiro aceito, segundo recusado |
| T7 | Tela envia preço alterado | Servidor usa o preço do cadastro |
| T8 | Mesma chave enviada duas vezes | Uma venda, um movimento de caixa |
| T9 | Troco de R$ 200, vendas de R$ 55,50 em dinheiro e R$ 79,80 em Pix, retirada de R$ 50 | Esperado em dinheiro: R$ 205,50 |
| T10 | Limite de R$ 150, dívida de R$ 86,40, venda de R$ 63,61 | Recusada. Com R$ 63,60, aceita |
| T11 | Venda com pagamento na entrega | Caixa só muda ao concluir a entrega |
| T12 | Entrega vai de "separar" direto para "entregue" | Recusada |
| T13 | 2 kg, 180 g por dia, comprados há 9 dias | 2 dias restantes, entra nos avisos |
| T14 | Pessoa da loja A abre ou altera produto da loja B | 404, nada muda |
| T15 | Duas vendas simultâneas do último saco | Uma venda, um erro de estoque, saldo 0 |
| T16 | Duas vendas no fiado simultâneas que juntas passam do limite | Uma aceita, outra recusada |
| T17 | Gerência sem a segunda etapa configurada abre o Financeiro | Vai para a tela de configurar a segunda etapa |

T15 e T16 precisam de duas conexões reais ao PostgreSQL. Cada execução usa o banco `loja_teste`, nunca o de desenvolvimento.

## 11. Fora da primeira versão

Nota fiscal, integração com maquininha, balança ou banco, envio automático de mensagens, tela para administrar várias lojas, venda on-line e uso sem internet. O comprovante precisa trazer "sem valor fiscal", e a loja continua emitindo nota pelo meio atual.

## 12. Perguntas para a loja

- [ ] Quantos produtos, clientes e usuários existem hoje?
- [ ] Há planilha ou sistema de onde importar cadastros?
- [x] O Balcão pode receber fiado? Decidido em 22/12/2026: sim. Mudar o limite de fiado continua só com a Gerência.
- [ ] O limite de 5% de desconto e o prazo de 30 dias do fiado servem?
- [ ] Vende medicamentos ou outros produtos com controle próprio?
- [x] Há produto sem validade, como coleira? Decidido em 22/12/2026: a validade continua obrigatória para todos os produtos (regra E5).
- [ ] Quem cuida da hospedagem e do suporte?
- [ ] Qual é o investimento e a data de início?

## 13. Controle das etapas

- [ ] Protótipo aprovado pela loja
- [x] Etapa 1: base e acesso
- [x] Etapa 2: produtos e estoque
- [x] Etapa 3: vendas e caixa
- [x] Etapa 4: clientes, fiado e entregas
- [x] Etapa 5: início e financeiro
- [x] Etapa 6: produção

# Ambiente de teste no Umbrel

O Umbrel do Bruno mostra a versão mais nova da `main`, com a loja inventada. É para experimentar e mostrar o sistema: **não cadastre dados reais de clientes.** Para a loja de verdade, siga o [guia de publicação](../README.md).

Como uma mudança chega lá:

1. Você ou o Luan envia a mudança numa branch e abre um pull request para a `main`.
2. O GitHub Actions roda os testes automáticos e um ensaio: instala o sistema como o Umbrel faria, entra com uma pessoa de exemplo, desliga, liga e confere se nada se perdeu.
3. Quando o pull request entra na `main`, o Actions gera a versão nova.
4. O Umbrel mostra a atualização na loja de aplicativos. Um clique instala, e os dados continuam.

Mudança só em texto (`.md`) ou no protótipo não gera versão.

## Instalar pela primeira vez

Precisa do umbrelOS 2.0 ou mais novo.

1. **Espere a primeira versão.** Na aba [Actions](https://github.com/Brunodomin76/csdrc-saco-cheio/actions), a primeira publicação para em "Conferir se o Umbrel consegue baixar". É esperado: o GitHub cria o pacote como privado.
2. **Torne o pacote público, uma única vez.** No seu perfil do GitHub, abra **Packages**, depois `csdrc-saco-cheio`, **Package settings** e, no fim da página, **Change visibility**, **Public**. O pacote só tem o sistema, sem senhas nem dados. O GitHub não deixa voltar para privado.
3. Volte ao Actions, abra a publicação que parou e clique em **Re-run failed jobs**. Espere ficar verde.
4. No Umbrel, abra a **App Store**, o menu de três pontos e **Lojas de Aplicativos da Comunidade** (Community App Stores). Cole o endereço e adicione:

   ```text
   https://github.com/Brunodomin76/csdrc-saco-cheio
   ```

5. Abra a loja **Saco Cheio** e instale o **Saco Cheio (teste)**. Na primeira vez, leva alguns minutos.
6. O Umbrel mostra o usuário `balcao.exemplo` e uma senha comprida. Copie: ela vale também para `entregador.exemplo` e `gerencia.exemplo`.
7. O sistema abre em <https://umbrel.local:7480>. O navegador pode avisar sobre o certificado, porque quem o emite é o seu Umbrel. Confira o endereço e prossiga.

## Trabalhar em dois

Cada um altera o código no próprio computador, na própria branch, e testa ali com o `rodar.cmd`. O Umbrel é o lugar em comum, depois que a mudança entra na `main`.

Começar uma mudança, sempre a partir da `main` atual:

```bash
git switch main
```

```bash
git pull
```

```bash
git switch -c nome-da-mudanca
```

Enviar:

```bash
git push -u origin nome-da-mudanca
```

Depois, abra o pull request no GitHub, peça para o outro olhar e junte quando os testes ficarem verdes. Mudanças pequenas e frequentes evitam que um atropele o outro.

Se a mudança criar uma migração, gere de novo o `producao/banco/migracoes.sql`, como explica o [guia de publicação](../README.md#para-quem-altera-o-código). Quando os dois criarem migrações ao mesmo tempo, quem juntar por último atualiza a branch com a `main` e refaz a sua.

## Acesso do Luan ao Umbrel

- **Na mesma rede:** <https://umbrel.local:7480>. O Umbrel pede o login dele antes do sistema. Para o Luan não precisar da senha do Umbrel, desligue **Exigir login do Umbrel** (Require Umbrel login) nas configurações do aplicativo; o login do próprio sistema continua.
- **De outra casa:** instale o Tailscale pela loja do Umbrel e compartilhe o aparelho com a conta dele. Não abra portas no roteador.

## Cuidados

- Não edite à mão a versão em `sacocheio-loja/`: o Actions troca a cada publicação.
- Não mude os nomes `sacocheio` e `sacocheio-loja`: para o Umbrel, seria outro aplicativo, com o banco vazio.
- Desinstalar o aplicativo apaga os dados dele. É também o jeito de recomeçar do zero.
- Se algo não abrir, use a opção de solução de problemas do aplicativo no Umbrel e copie os registros.

## Como funciona por dentro

| Parte | O que faz |
| --- | --- |
| [`umbrel-app-store.yml`](../../umbrel-app-store.yml) | Faz do repositório uma loja do Umbrel |
| [`sacocheio-loja/`](../../sacocheio-loja) | O aplicativo: versão, porta, senhas geradas pelo Umbrel e contêineres |
| `banco.Dockerfile`, `atualizar-banco.sh` | O PostgreSQL com as migrações, aplicadas a cada início |
| `ensaiar.sh` | O ensaio de instalação que roda no Actions |
| [`testar-e-publicar.yml`](../../.github/workflows/testar-e-publicar.yml) | A automação |

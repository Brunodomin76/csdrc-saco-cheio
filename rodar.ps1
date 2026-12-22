# Prepara e abre o sistema neste computador. Pode rodar de novo quando quiser: só faz o que faltar.
# Quem começa é o rodar.cmd, ou o testar.cmd para rodar os testes. O banco fica no PostgreSQL deste computador; o Docker
# só entra se já estiver aberto e o PostgreSQL não estiver instalado. Se ConnectionStrings:Loja já estiver definida, vale ela.
param(
    [switch]$Testar,
    # Só precisa ser informada se o PostgreSQL não usar a porta padrão.
    [int]$Porta = 5432
)

# O PowerShell 5 trataria qualquer aviso dos programas como falha. Aqui, o que vale é o código de saída de cada um.
$ErrorActionPreference = 'Continue'
Set-Location -LiteralPath $PSScriptRoot
# Sem isto, o PowerShell 5 estraga acentos ao passar texto para outro programa.
$OutputEncoding = New-Object System.Text.UTF8Encoding $false
# E isto evita um caractere invisível no começo do texto, que o dotnet user-secrets recusa.
[Console]::InputEncoding = $OutputEncoding

$projeto = 'src/LojaRacao.Web'
$banco = 'loja-pg'
$endereco = 'https://localhost:7443'

function Parar($mensagem) {
    Write-Host ''
    Write-Host $mensagem -ForegroundColor Red
    exit 1
}
function Passo($texto) { Write-Host ''; Write-Host "== $texto" -ForegroundColor Cyan }
function Existe($programa) { $null -ne (Get-Command $programa -ErrorAction SilentlyContinue) }

function Instalar($nome, $pacote, $opcoes) {
    if (-not (Existe winget)) { Parar "Falta $nome. Instale e rode de novo." }
    if ((Read-Host "Falta $nome. Instalar agora? (S/N)") -notmatch '^\s*s') { Parar "Sem $nome não dá para continuar." }
    winget install --id $pacote --exact --source winget @opcoes
    if ($LASTEXITCODE -ne 0) { Parar "A instalação de $nome não terminou. Veja a mensagem acima." }
    $env:Path = [Environment]::GetEnvironmentVariable('Path', 'Machine') + ';' + [Environment]::GetEnvironmentVariable('Path', 'User')
}
function TemSdk { (Existe dotnet) -and [bool](@(dotnet --list-sdks) -match '^10\.') }
function AcharPsql {
    Get-ChildItem "$env:ProgramFiles\PostgreSQL\*\bin\psql.exe" -ErrorAction SilentlyContinue |
        Where-Object { $_.Directory.Parent.Name -match '^\d+$' -and [int]$_.Directory.Parent.Name -ge 18 } |
        Sort-Object { [int]$_.Directory.Parent.Name } -Descending | Select-Object -First 1 -ExpandProperty FullName
}
function LerConexao($nome) {
    $linha = @(dotnet user-secrets --project $projeto list) -match "^ConnectionStrings:$nome = "
    if ($linha) { @($linha)[0].Substring("ConnectionStrings:$nome = ".Length) }
}
function Conexao($base, $senha) {
    $c = New-Object System.Data.Common.DbConnectionStringBuilder
    $c['Host'] = 'localhost'; $c['Port'] = $Porta; $c['Database'] = $base; $c['Username'] = 'postgres'; $c['Password'] = $senha
    $c.ConnectionString
}

Passo 'Conferindo o que está instalado'
if (-not (TemSdk)) {
    Instalar 'o SDK do .NET 10' 'Microsoft.DotNet.SDK.10' @()
    if (-not (TemSdk)) { Parar 'O SDK foi instalado. Feche esta janela e rode de novo.' }
}

$segredos = @(dotnet user-secrets --project $projeto list)
if ($LASTEXITCODE -ne 0) { Parar 'Não consegui ler as configurações do projeto. Veja a mensagem acima.' }
$temConexao = [bool]($segredos -match '^ConnectionStrings:Loja = ')

$temDocker = Existe docker
if ($temDocker) {
    docker info *> $null
    $temDocker = $LASTEXITCODE -eq 0
}

# A porta 5434 é a que este arquivo usa quando cria o banco no Docker.
$conexaoNoDocker = $temConexao -and (LerConexao 'Loja') -match '(?i)host=localhost;port=5434;'
if ($conexaoNoDocker -and -not $temDocker) {
    Write-Host 'Da última vez, o banco ficou no Docker, que está fechado ou não está mais instalado.'
    if ((Read-Host 'Passar a usar o PostgreSQL deste computador, começando de novo com a loja de exemplo? (S/N)') -notmatch '^\s*s') {
        Parar 'Para continuar com os dados de antes, abra o Docker Desktop, espere ele iniciar e rode de novo.'
    }
    $temConexao = $conexaoNoDocker = $false
}

$psql = AcharPsql
if (-not $temConexao -and ($psql -or -not $temDocker)) {
    if (-not $psql) {
        Write-Host 'O instalador do PostgreSQL vai pedir para você criar uma senha. Anote: ela será usada daqui a pouco.'
        Instalar 'o PostgreSQL 18' 'PostgreSQL.PostgreSQL.18' @('--interactive')
        $psql = AcharPsql
        if (-not $psql) { Parar 'Não encontrei o PostgreSQL 18. Confira a instalação e rode de novo.' }
    }

    Passo 'Preparando o banco no PostgreSQL deste computador'
    $entrou = $false
    for ($i = 0; $i -lt 3 -and -not $entrou; $i++) {
        # Quem já usa a variável PGPASSWORD não precisa digitar.
        if ($i -gt 0 -or -not $env:PGPASSWORD) {
            $digitada = Read-Host 'Senha do usuário postgres, criada na instalação do PostgreSQL' -AsSecureString
            $env:PGPASSWORD = (New-Object System.Net.NetworkCredential('', $digitada)).Password
        }
        & $psql -w -h localhost -p $Porta -U postgres -d postgres -Atc 'select 1' | Out-Null
        $entrou = $LASTEXITCODE -eq 0
    }
    if (-not $entrou) { Parar 'Não consegui entrar no PostgreSQL. Confira a senha e se ele está ligado, e rode de novo.' }

    foreach ($base in 'loja_dev', 'loja_teste') {
        $existe = & $psql -w -h localhost -p $Porta -U postgres -d postgres -Atc "select 1 from pg_database where datname = '$base'"
        if ($existe -ne '1') {
            & $psql -w -h localhost -p $Porta -U postgres -d postgres -qc "create database $base"
            if ($LASTEXITCODE -ne 0) { Parar "Não consegui criar o banco $base." }
        }
    }
    # Vai pela entrada, e não como argumento, para a senha não aparecer na lista de programas abertos.
    @{ 'ConnectionStrings:Loja' = (Conexao 'loja_dev' $env:PGPASSWORD); 'ConnectionStrings:LojaTeste' = (Conexao 'loja_teste' $env:PGPASSWORD) } |
        ConvertTo-Json -Compress | dotnet user-secrets --project $projeto set | Out-Null
    if ($LASTEXITCODE -ne 0) { Parar 'Não consegui guardar a conexão com o banco.' }
    $temConexao = $true
}

if ($Testar) {
    if (-not (LerConexao 'LojaTeste')) { Parar 'Falta a conexão ConnectionStrings:LojaTeste. Veja "Como começar" no README.' }
    Passo 'Rodando os testes. Eles usam só o banco loja_teste, que é apagado a cada vez'
    dotnet test --nologo
    if ($LASTEXITCODE -ne 0) { Parar 'Algum teste falhou ou o sistema não compilou. Se ele estiver aberto em outra janela, feche-a e rode de novo.' }
    Write-Host 'Todos os testes passaram.' -ForegroundColor Green
    exit 0
}

$usaDocker = $false
if ($temDocker -and ($conexaoNoDocker -or -not $temConexao)) {
    docker container inspect $banco *> $null
    $usaDocker = $LASTEXITCODE -eq 0
}

if (-not $temConexao -or $usaDocker) {
    Passo 'Ligando o banco de dados'
    if ($usaDocker) {
        docker start $banco | Out-Null
    }
    else {
        # Senha sorteada, só deste computador. A porta 5434 evita um PostgreSQL que já esteja instalado.
        $senha = [guid]::NewGuid().ToString('N')
        docker run -d --name $banco -e "POSTGRES_PASSWORD=$senha" -e POSTGRES_DB=loja_dev -p 127.0.0.1:5434:5432 -v loja-pg-dados:/var/lib/postgresql postgres:18 | Out-Null
        $usaDocker = $true
    }
    if ($LASTEXITCODE -ne 0) { Parar 'O banco de dados não ligou. Veja a mensagem acima.' }

    $pronto = $false
    for ($i = 0; $i -lt 60 -and -not $pronto; $i++) {
        docker exec $banco pg_isready -h localhost -U postgres -d loja_dev *> $null
        $pronto = $LASTEXITCODE -eq 0
        if (-not $pronto) { Start-Sleep -Seconds 1 }
    }
    if (-not $pronto) { Parar "O banco de dados demorou demais para ligar. Rode de novo; se repetir, veja: docker logs $banco" }
}

if (-not $temConexao) {
    $variavel = @(docker container inspect -f '{{range .Config.Env}}{{println .}}{{end}}' $banco) -match '^POSTGRES_PASSWORD='
    $porta = (@(docker port $banco 5432)[0] -split ':')[-1]
    if (-not $variavel -or -not $porta) { Parar "Não consegui ler a senha ou a porta do banco $banco." }
    $senha = @($variavel)[0].Substring('POSTGRES_PASSWORD='.Length)
    dotnet user-secrets --project $projeto set 'ConnectionStrings:Loja' "Host=localhost;Port=$porta;Database=loja_dev;Username=postgres;Password=$senha" | Out-Null
    if ($LASTEXITCODE -ne 0) { Parar 'Não consegui guardar a conexão com o banco.' }
}

Passo 'Preparando o sistema (na primeira vez, leva alguns minutos)'
dotnet tool restore | Out-Null
if ($LASTEXITCODE -ne 0) { Parar 'Não consegui baixar as ferramentas. Confira a internet e rode de novo.' }
dotnet build $projeto --nologo -v quiet
if ($LASTEXITCODE -ne 0) { Parar 'O sistema não compilou. Se ele já estiver aberto em outra janela, feche-a e rode de novo.' }
Write-Host 'Na primeira vez aparece um "fail" sobre __EFMigrationsHistory. É normal: a tabela ainda não existe.'
dotnet ef database update --no-build --project $projeto
if ($LASTEXITCODE -ne 0) { Parar 'Não consegui criar as tabelas no banco. Veja a mensagem acima.' }

# A loja de exemplo só entra em banco deste computador. Uma conexão para outro lugar fica como está.
$local = $false
if (-not $usaDocker -and $psql) {
    $c = New-Object System.Data.Common.DbConnectionStringBuilder
    $c.set_ConnectionString((LerConexao 'Loja'))
    $local = "$($c['Host'])" -eq 'localhost' -and "$($c['Database'])" -eq 'loja_dev' -and $c.ContainsKey('Password') -and $c.ContainsKey('Username')
}
if ($usaDocker -or $local) {
    Passo 'Conferindo a loja de exemplo'
    $consulta = 'select count(*) from usuario'
    if ($local) {
        $env:PGPASSWORD = $c['Password']
        $portaBanco = if ($c.ContainsKey('Port')) { $c['Port'] } else { 5432 }
    }
    function Contar {
        if ($usaDocker) { "$(docker exec $banco psql -U postgres -d loja_dev -Atc $consulta)".Trim() }
        else { "$(& $psql -w -h localhost -p $portaBanco -U $c['Username'] -d loja_dev -Atc $consulta)".Trim() }
    }
    if ((Contar) -eq '0') { Write-Host 'Crie agora a senha para entrar no sistema. Ela não aparece enquanto você digita.' }
    # No Docker, roda sempre uma vez, para acrescentar o que faltar. No PostgreSQL do computador, só se estiver vazio.
    for ($i = 0; $i -lt 3 -and ($usaDocker -or (Contar) -eq '0'); $i++) {
        dotnet run --no-build --project $projeto -- dados-ficticios
        if ((Contar) -ne '0') { break }
    }
    if ((Contar) -eq '0') { Parar 'A loja de exemplo não foi criada. Rode de novo e use uma senha com pelo menos 12 caracteres.' }
}
$env:PGPASSWORD = $null

dotnet dev-certs https --check --trust *> $null
if ($LASTEXITCODE -ne 0) {
    Passo 'Liberando o endereço seguro. Se o Windows perguntar se confia no certificado, responda Sim'
    dotnet dev-certs https --trust
}

Passo "Abrindo $endereco"
Write-Host 'Comece com o usuário balcao.exemplo e a senha que você criou. Para vender, abra antes o caixa.'
Write-Host 'Deixe esta janela aberta enquanto usa o sistema. Para parar, aperte Ctrl+C.'

# Abre o navegador quando o site responder.
$null = Start-Job -ArgumentList $endereco -ScriptBlock {
    param($endereco)
    for ($i = 0; $i -lt 60; $i++) {
        Start-Sleep -Seconds 1
        $conexao = New-Object System.Net.Sockets.TcpClient
        try { $conexao.Connect('localhost', ([uri]$endereco).Port); Start-Process $endereco; return } catch { } finally { $conexao.Close() }
    }
}
dotnet run --no-build --project $projeto

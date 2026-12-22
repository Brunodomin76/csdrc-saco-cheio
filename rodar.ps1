# Prepara e abre o sistema neste computador. Pode rodar de novo quando quiser: só faz o que faltar.
# Quem começa é o rodar.cmd. Usa o Docker para o banco, a não ser que ConnectionStrings:Loja já esteja definida.

# O PowerShell 5 trataria qualquer aviso dos programas como falha. Aqui, o que vale é o código de saída de cada um.
$ErrorActionPreference = 'Continue'
Set-Location -LiteralPath $PSScriptRoot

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

Passo 'Conferindo o que está instalado'
if (-not (Existe dotnet) -or -not (@(dotnet --list-sdks) -match '^10\.')) {
    Parar "Falta o SDK do .NET 10. Instale com o comando abaixo, feche esta janela e rode de novo:`n  winget install Microsoft.DotNet.SDK.10"
}

$segredos = @(dotnet user-secrets --project $projeto list)
if ($LASTEXITCODE -ne 0) { Parar 'Não consegui ler as configurações do projeto. Veja a mensagem acima.' }
$temConexao = [bool]($segredos -match '^ConnectionStrings:Loja = ')

$temDocker = Existe docker
if ($temDocker) {
    docker info *> $null
    $temDocker = $LASTEXITCODE -eq 0
}
if (-not $temConexao -and -not $temDocker) {
    if (Existe docker) { Parar 'O Docker está fechado. Abra o Docker Desktop, espere ele iniciar e rode de novo.' }
    Parar "Falta o Docker, usado para o banco de dados. Instale com o comando abaixo, reinicie o computador, abra o Docker Desktop e rode de novo:`n  winget install Docker.DockerDesktop"
}

$usaDocker = $false
if ($temDocker) {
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

if ($usaDocker) {
    Passo 'Carregando a loja de exemplo'
    function Contar { "$(docker exec $banco psql -U postgres -d loja_dev -Atc 'select count(*) from usuario')".Trim() }
    if ((Contar) -eq '0') { Write-Host 'Crie agora a senha para entrar no sistema. Ela não aparece enquanto você digita.' }
    for ($i = 0; $i -lt 3; $i++) {
        dotnet run --no-build --project $projeto -- dados-ficticios
        if ((Contar) -ne '0') { break }
    }
    if ((Contar) -eq '0') { Parar 'A loja de exemplo não foi criada. Rode de novo e use uma senha com pelo menos 12 caracteres.' }
}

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

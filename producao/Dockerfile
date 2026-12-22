# Compila no processador de quem constrói; o resultado roda em qualquer um.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS compilar
WORKDIR /fonte
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1
COPY global.json Directory.Build.props ./
COPY src/LojaRacao.Web/LojaRacao.Web.csproj src/LojaRacao.Web/
RUN dotnet restore src/LojaRacao.Web
COPY src src
RUN dotnet publish src/LojaRacao.Web -c Release --no-restore -o /pronto

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=compilar /pronto .
# A pasta nasce do usuário sem privilégios, e o volume herda esse dono.
RUN install -d -o $APP_UID -g $APP_UID -m 700 /chaves
USER $APP_UID
ENTRYPOINT ["dotnet", "LojaRacao.Web.dll"]

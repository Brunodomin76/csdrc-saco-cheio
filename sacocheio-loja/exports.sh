# Senhas do banco. Cada Umbrel gera as suas, sempre iguais, e elas nunca vão para o Git.
export APP_SACOCHEIO_LOJA_SENHA_POSTGRES="$(derive_entropy "${app_entropy_identifier}-postgres")"
export APP_SACOCHEIO_LOJA_SENHA_APP="$(derive_entropy "${app_entropy_identifier}-app")"
export APP_SACOCHEIO_LOJA_SENHA_BACKUP="$(derive_entropy "${app_entropy_identifier}-backup")"

# Aplicação manual da migration de administrador raiz e reunião

Migration preparada: `20261208150000_AddRootAdministratorAndMeetingLink`.

Script idempotente gerado pelo EF Core:
[`20261208150000_AddRootAdministratorAndMeetingLink.idempotent.sql`](../scripts/migrations/20261208150000_AddRootAdministratorAndMeetingLink.idempotent.sql)

Este procedimento é para execução manual pelo responsável pelo PostgreSQL. O script foi gerado e revisado sem conexão com o banco; não é evidência de aplicação.

## O que o script altera

- Adiciona `usuarios.administrador_raiz BOOLEAN NOT NULL DEFAULT FALSE`.
- Cria `ux_usuarios_admin_raiz`, índice único parcial em `administrador_raiz` para linhas em que o valor é `TRUE`.
- Adiciona `eventos.link_reuniao VARCHAR(2048) NULL`.
- Registra a migration em `__EFMigrationsHistory`.

As colunas novas não substituem nem reescrevem campos existentes. As contas existentes recebem `FALSE`; os eventos existentes recebem `NULL`. O seed da aplicação, executado depois da migration quando a API iniciar, pode marcar uma conta como raiz. O downgrade remove as duas colunas e descarta os valores gravados nelas.

## Pré-verificações

1. Confirme que o alvo é o PostgreSQL de produção correto e que há uma janela de manutenção aprovada. Não coloque URL, senha ou outros segredos no histórico do shell ou em tickets.
2. Consulte o histórico e confirme que **as três migrations anteriores estão aplicadas** e que a migration atual ainda não está registrada:

   ```sql
   SELECT "MigrationId", "ProductVersion"
   FROM "__EFMigrationsHistory"
   WHERE "MigrationId" IN (
     '20261204000000_InitialCreate',
     '20261205201157_AddActivityDetails',
     '20261206120000_IncreaseTicketCodeLength',
     '20261208150000_AddRootAdministratorAndMeetingLink'
   )
   ORDER BY "MigrationId";
   ```

   O resultado deve conter exatamente os três IDs anteriores, com os product versions registrados, e não deve conter `20261208150000_AddRootAdministratorAndMeetingLink`. Se faltar qualquer migration anterior ou a atual já estiver registrada, interrompa e investigue o histórico antes de prosseguir. O script idempotente gerado para o intervalo não valida a presença das migrations anteriores.

3. Confirme que não há schema parcialmente alterado sem a correspondente linha no histórico:

   ```sql
   SELECT table_name, column_name
   FROM information_schema.columns
   WHERE table_schema = current_schema()
     AND ((table_name = 'usuarios' AND column_name = 'administrador_raiz')
       OR (table_name = 'eventos' AND column_name = 'link_reuniao'));
   ```

   Se qualquer coluna já existir enquanto a migration não estiver registrada, interrompa o procedimento e investigue o drift. Não tente tornar o schema manualmente compatível para forçar a execução.

4. Confirme que as tabelas esperadas existem no schema que será usado pela migration. As tabelas estão sem qualificação de schema no mapeamento EF, então o `search_path` do operador deve apontar para o schema correto:

   ```sql
   SELECT table_schema, table_name
   FROM information_schema.tables
   WHERE table_schema = current_schema()
     AND table_name IN ('usuarios', 'eventos');
   ```

   O resultado deve conter ambas as tabelas. Não execute o script contra outro schema por causa de um `search_path` diferente do esperado pela aplicação.

5. Confirme que o índice não foi criado fora do histórico da migration:

   ```sql
   SELECT schemaname, tablename, indexname, indexdef
   FROM pg_indexes
   WHERE indexname = 'ux_usuarios_admin_raiz';
   ```

   O resultado deve estar vazio antes da migration. Se o índice existir, mesmo que pareça ter a mesma definição, interrompa para investigar schema e histórico divergentes; não deixe o script idempotente tentar recriá-lo.

6. Identifique a conta que o seed deverá marcar. O mapeamento confirma os nomes `usuarios.id`, `nome`, `email`, `papel`, `ativo` e `excluido_em`; `papel` é armazenado como texto, com o valor `Administrador`. Antes da migration, use apenas essas colunas:

   ```sql
   SELECT lower(btrim(email)) AS email_normalizado,
          count(*) AS quantidade,
          array_agg(id) AS ids
   FROM usuarios
   WHERE lower(btrim(email)) = lower(btrim('<SEED_ADMIN_EMAIL>'))
   GROUP BY lower(btrim(email));
   ```

   A consulta deve retornar exatamente um grupo e `quantidade = 1`, contando também contas excluídas logicamente e inativas. Em seguida, confira os atributos dessa conta:

   ```sql
   SELECT id, nome, email, papel, ativo, excluido_em
   FROM usuarios
   WHERE lower(btrim(email)) = lower(btrim('<SEED_ADMIN_EMAIL>'));
   ```

   Critérios para aprovar: exatamente uma conta correspondente após `lower(btrim(email))`; `email` armazenado igual a `lower(btrim('<SEED_ADMIN_EMAIL>'))` (o login compara e-mail canônico em minúsculas); `papel = 'Administrador'`; `ativo = TRUE`; `excluido_em IS NULL`; e identidade confirmada pelo responsável do sistema. Use parâmetro seguro ou substituição controlada ao preencher o e-mail, sem registrar segredos. O seed ignora filtros globais ao detectar duplicidades, portanto contas excluídas também contam para a ambiguidade. Não prossiga se houver variação de caixa/espaços, duplicidade, conta inativa, excluída ou com papel diferente: a correção não promove outra conta nem cria conta administrativa automaticamente.

7. Gere um backup consistente pelo procedimento aprovado para o ambiente. Uma opção é um dump custom-format por cliente PostgreSQL executado em estação de operação restrita, com a conexão fornecida por mecanismo seguro:

   ```bash
   pg_dump --format=custom --no-owner --no-acl \
     --file="$BACKUP_FILE" "$PRODUCTION_DATABASE_URL"
   pg_restore --list "$BACKUP_FILE" >/dev/null
   ```

   Verifique o código de saída, proteja o arquivo com permissões restritas e confirme a restauração desse backup em ambiente isolado. Um arquivo existente, sem restauração ensaiada, não é backup validado.

8. Teste o mesmo script e o processo de restauração em uma cópia compatível do banco. Confirme também a versão PostgreSQL e a conectividade da ferramenta de operação antes da janela.

## Aplicação manual

O script foi gerado com este comando, executado da raiz de `Sge-backbone`:

```bash
DOTNET_ROLL_FORWARD=Major dotnet ef migrations script \
  20261206120000_IncreaseTicketCodeLength \
  20261208150000_AddRootAdministratorAndMeetingLink \
  --idempotent --no-build \
  --project src/Sge.Infrastructure/Sge.Infrastructure.csproj \
  --startup-project src/Sge.Api/Sge.Api.csproj \
  --output scripts/migrations/20261208150000_AddRootAdministratorAndMeetingLink.idempotent.sql
```

`DOTNET_ROLL_FORWARD=Major` foi necessário porque o ambiente de geração tinha o SDK/runtime .NET 8, enquanto a aplicação alvo é `net6.0`. `--no-build` usou assemblies que já haviam compilado com sucesso. A geração não requer nem usou conexão com o banco.

Na janela, pause a API para impedir que ela continue falhando por migrations pendentes. Garanta que haverá somente uma execução do script por vez. O responsável pelo banco deve fornecer a URL por canal seguro e executar o script com `psql`:

```bash
psql "$PRODUCTION_DATABASE_URL" \
  --set ON_ERROR_STOP=on \
  --file scripts/migrations/20261208150000_AddRootAdministratorAndMeetingLink.idempotent.sql
```

O script do provider usa `START TRANSACTION`/`COMMIT` e condiciona cada operação à ausência do ID na tabela de histórico. Isso o torna idempotente segundo o histórico EF. Não protege contra schema alterado manualmente sem registro na tabela; por isso as pré-verificações são obrigatórias. A migration atual é emitida somente; a migration anterior precisa estar aplicada. Não use `--idempotent` como substituto da verificação de dependências.

## Verificação após a aplicação

Primeiro confirme os quatro IDs relevantes no histórico; os três anteriores precisam continuar presentes e a atual deve aparecer uma vez:

```sql
SELECT "MigrationId", "ProductVersion"
FROM "__EFMigrationsHistory"
WHERE "MigrationId" IN (
  '20261204000000_InitialCreate',
  '20261205201157_AddActivityDetails',
  '20261206120000_IncreaseTicketCodeLength',
  '20261208150000_AddRootAdministratorAndMeetingLink'
)
ORDER BY "MigrationId";
```

Confirme tipos, nulabilidade e default:

```sql
SELECT table_name, column_name, data_type, is_nullable, column_default
FROM information_schema.columns
WHERE table_schema = current_schema()
  AND ((table_name = 'usuarios' AND column_name = 'administrador_raiz')
    OR (table_name = 'eventos' AND column_name = 'link_reuniao'))
ORDER BY table_name, column_name;
```

Confirme definição e unicidade do índice parcial:

```sql
SELECT indexname, indexdef
FROM pg_indexes
WHERE schemaname = current_schema()
  AND indexname = 'ux_usuarios_admin_raiz';
```

Antes de iniciar a API, se já houver qualquer linha com `administrador_raiz = TRUE` (por exemplo, schema parcialmente aplicado ou tentativa anterior de inicialização), confirme que há exatamente uma e que a identidade é a conta aprovada. Se a raiz estiver inativa, excluída, com papel diferente de Administrador ou não for a conta esperada, **não inicie a API nem altere `SEED_ADMIN_EMAIL` para forçar transferência**; mantenha a aplicação parada e encaminhe para intervenção manual controlada. O seed agora também interrompe a inicialização nesses casos. Após a inicialização, confirme novamente:

```sql
SELECT id, nome, email, papel, ativo, excluido_em, administrador_raiz
FROM usuarios
WHERE administrador_raiz = TRUE;
```

Não inicialize a versão se a linha estiver ausente ou identificar outra conta. Acompanhe os logs de inicialização, confirme que não há migrations pendentes e faça uma verificação funcional autenticada do acesso administrativo. Não exponha links de reunião em logs ou relatórios.

## Recuperação

- **Erro durante o script:** com `ON_ERROR_STOP`, o cliente encerra ao primeiro erro. O script está dentro de uma transação; confirme que o registro da migration está ausente e que as colunas/índice não foram parcialmente deixados. Não repita às cegas: se o estado divergir do esperado, pare e compare com o backup.
- **Script concluído, aplicação ainda indisponível:** mantenha a API pausada, preserve logs, confirme o histórico, schema e configuração de `SEED_ADMIN_EMAIL`. Corrija a causa e só então inicie novamente.
- **Precisa desfazer após a migration:** o `Down` descarta `link_reuniao` e `administrador_raiz`. Prefira restaurar o backup validado em uma janela coordenada, considerando gravações feitas depois do backup. Não rode downgrade automático sem exportar os valores novos e validar o plano de recuperação em cópia isolada.

Não há procedimento de recuperação executado ou validado contra o PostgreSQL de produção neste trabalho.

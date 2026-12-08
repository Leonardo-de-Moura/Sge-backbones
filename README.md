# Sge-backbone

Backend REST do **SGE-IFCE** (Sistema de Gerenciamento de Eventos do IFCE), construído em **C# / .NET 6.0** com Clean Architecture, PostgreSQL 14+, autenticação JWT + refresh token opaco com rotação e RBAC hierárquico (`Administrador > Professor > Aluno`).

## Arquitetura e Estrutura

```text
Sge-backbone/
├── Sge-backbone.sln
├── Dockerfile
├── docker-compose.yml
├── .env.example
├── db/
│   └── 001_initial_schema.sql          # Schema PostgreSQL 14+ idempotente + __EFMigrationsHistory
├── docs/
│   ├── CONTRATO_API.md                 # Contrato REST completo (Front espera x API entrega)
│   ├── AJUSTES_FRONTEND.md             # Recomendações e divergências mapeadas no frontend
│   └── MODELO_DADOS.md                 # Diagrama ER e dicionário de dados PostgreSQL
├── src/
│   ├── Sge.Domain/                     # Entidades, enums, mapeamentos e exceções de domínio
│   ├── Sge.Application/                # DTOs, validadores FluentValidation e serviços de caso de uso
│   ├── Sge.Infrastructure/             # EF Core 6 (Npgsql), migrations, seed, BCrypt, JWT, Brevo, PDF
│   └── Sge.Api/                        # Controllers REST, middlewares de segurança, filtros e Program.cs
└── tests/
    ├── Sge.UnitTests/                  # Testes unitários de segurança, regras de domínio e validadores
    └── Sge.IntegrationTests/           # Testes end-to-end com WebApplicationFactory<Program>
```

## Stack Obrigatória

- **.NET 6.0 (`net6.0`)** — ASP.NET Core Web API com Controllers
- **Entity Framework Core 6.0.33** + **Npgsql.EntityFrameworkCore.PostgreSQL 6.0.29** (PostgreSQL 14+)
- **JWT Bearer 6.0.33** (`HS256`, `ClockSkew = TimeSpan.Zero`) + **BCrypt.Net-Next 4.0.3** (work factor 12)
- **FluentValidation 11.9.2** com filtro global de validação e envelope padrão `ApiResponse<T>`
- **Serilog** estruturado, **AspNetCoreRateLimit 5.0.0** e **Swashbuckle** (habilitado apenas em `Development`)
- **Brevo Transactional Email API** via `HttpClient` tipado (`BrevoEmailService`, sem SDK/SMTP)

## Controles de Segurança

- **Autenticação e sessão**: access token JWT curto (15 min) e refresh token opaco CSPRNG em cookie `HttpOnly` (`SameSite=None; Secure; Partitioned` em HTTPS/produção), armazenado apenas como hash SHA-256 no banco, com rotação por uso e revogação de toda a família em caso de reuso.
- **Proteção de conta**: confirmação obrigatória de e-mail, política de senha forte, bloqueio temporário após 5 falhas consecutivas (HTTP `423`), mensagens genéricas em login/esqueci-senha e revogação de refresh tokens após redefinição de senha.
- **Autorização e integridade**: `FallbackPolicy` exigindo usuário autenticado por padrão, `[AllowAnonymous]` apenas nas rotas públicas explicitamente marcadas, verificação de propriedade (`organizador_id == actorId`) contra IDOR e proteção administrativa contra auto-rebaixamento, auto-desativação ou remoção do último administrador ativo.
- **Proteção HTTP e dados**: CORS restrito por allowlist (`Cors:AllowedOrigins`), cabeçalhos de segurança (`X-Content-Type-Options`, `Content-Security-Policy`, `Referrer-Policy`, `Cache-Control: no-store` em `/api/auth`), rate limiting por IP/endpoint e exclusão lógica + controle de concorrência otimista (`xmin`) em eventos e inscrições.

## Configuração e Execução

1. **Configure as variáveis de ambiente**:
   ```bash
   cp .env.example .env
   # Preencha POSTGRES_PASSWORD, JWT_SECRET (>= 32 chars), BREVO_API_KEY,
   # EMAIL_FROM_ADDRESS, FRONTEND_BASE_URL, SEED_ADMIN_EMAIL e SEED_ADMIN_PASSWORD antes de subir.
   ```
   Para desenvolvimento local sem sobrescrever `.env`, execute `npm run backend:setup-local` na raiz do workspace. Isso cria `.env.local` com credenciais aleatórias; o arquivo é ignorado pelo Git e não deve ser usado em produção.
   No Brevo, configure a API key e verifique o domínio/remetente usado em `EMAIL_FROM_ADDRESS`.

2. **Suba PostgreSQL + API via Docker Compose**:
   ```bash
   docker compose --env-file .env.local up --build
   ```
   A API ficará disponível em `http://localhost:5000` (health check em `GET /health`).

3. **Execução local com .NET 6 SDK**:
   ```bash
   dotnet restore Sge-backbone.sln
   dotnet ef database update --project src/Sge.Infrastructure --startup-project src/Sge.Api
   dotnet run --project src/Sge.Api
   ```

4. **Schema SQL alternativo (idempotente)**:
   Caso deseje provisionar o banco manualmente antes da aplicação iniciar:
   ```bash
   psql "$DATABASE_URL" -f db/001_initial_schema.sql
   ```

## Testes Automatizados

```bash
dotnet test Sge-backbone.sln
```

- `Sge.UnitTests`: valida ciclo de refresh/reuso, lockout, ownership de eventos, lotação de vagas, pré-requisito de presença para certificados, revogação, proteção do último admin e regras FluentValidation.
- `Sge.IntegrationTests`: executa fluxos completos HTTP via `WebApplicationFactory<Program>` cobrindo `/health`, autenticação com cookies, RBAC `401`/`403`, ciclo evento → QR Code → check-in → emissão/validação/download PDF de certificado e auditoria administrativa.

## Documentação Complementar

- [docs/CONTRATO_API.md](docs/CONTRATO_API.md)
- [docs/MODELO_DADOS.md](docs/MODELO_DADOS.md)
- [docs/AJUSTES_FRONTEND.md](docs/AJUSTES_FRONTEND.md)

## Deploy no Render

O blueprint `render.yaml` cria um PostgreSQL gerenciado e o serviço web Docker da API no plano gratuito. Ele já usa `https://sge-dasher.vercel.app` para `FRONTEND_BASE_URL` e `ALLOWED_ORIGINS`. Ao aplicar o Blueprint, preencha os valores secretos solicitados pelo Render: `BREVO_API_KEY`, `SEED_ADMIN_EMAIL` e `SEED_ADMIN_PASSWORD`. O JWT é gerado pelo Render. A URL PostgreSQL do Render é convertida para Npgsql usando TLS obrigatório e aceitando o certificado do provedor (`Trust Server Certificate=true`), necessário para o certificado apresentado por esse endpoint. Para connection strings configuradas diretamente, escolha a política TLS apropriada ao seu provedor. A API não aplica migrations automaticamente fora de `Development`; não aplique `db/001_initial_schema.sql` manualmente no banco criado pelo Blueprint.

**Limitações importantes do plano gratuito:** a API hiberna após 15 minutos sem tráfego e pode levar cerca de um minuto para voltar; o PostgreSQL gratuito expira 30 dias após a criação, tem armazenamento limitado e não oferece backups. Use-o apenas para teste/demonstração, não para dados importantes ou produção. Faça upgrade do banco antes do vencimento para preservar a disponibilidade.

Depois do primeiro deploy, copie o domínio HTTPS do serviço API para o rewrite em `sge-dash/vercel.json`. Revogue a chave antiga do Brevo que estava indevidamente presente na versão anterior de `.env.example` e use somente uma nova chave em segredos locais ignorados pelo Git e no painel do Render.

### Aplicação de migrations em produção

A API aplica migrations automaticamente somente em `Development`. Em produção e nos demais ambientes, ela verifica migrations pendentes e interrompe a inicialização com uma mensagem explícita. Para `20261208150000_AddRootAdministratorAndMeetingLink`, a migration adiciona a marca persistente do administrador raiz (padrão `false`, sem modificar as contas existentes) e o campo opcional `link_reuniao` (sem alterar registros de eventos existentes). O índice único parcial permite no máximo um usuário com `administrador_raiz = true` e não conflita com as linhas existentes, que recebem `false`.

Procedimento recomendado: confirme a versão e a lista de migrations pendentes; tire e valide um backup restaurável; teste a migration e a restauração em uma cópia do banco; interrompa a API durante a janela; gere e revise o SQL da migration; confirme por consulta somente leitura que `SEED_ADMIN_EMAIL` corresponde a uma conta ativa com papel Administrador; aplique o SQL revisado uma vez; confira `__EFMigrationsHistory`, a coluna, o índice e a marca raiz; só então inicie a nova versão. A inicialização fora de `Development` falha se ainda houver migrations pendentes. Não publique os valores secretos nem inclua links de reunião em logs ou artefatos de auditoria.

Para esta migration, a versão anterior é `20261206120000_IncreaseTicketCodeLength`. Uma reversão com `dotnet ef database update 20261206120000_IncreaseTicketCodeLength` remove `link_reuniao` e `administrador_raiz`, portanto descarta os links gravados e a marca do administrador raiz. Antes de qualquer downgrade, pare a API e exporte esses valores em armazenamento restrito; prefira restaurar o backup validado se a migration já recebeu gravações. Não aplique downgrade automático como rotina de rollback e nunca execute esse procedimento sem ensaio de restauração e aprovação operacional.

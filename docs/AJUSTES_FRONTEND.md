# Ajustes Recomendados no Frontend (`frontend/`)

> O repositório `frontend/` permanece **somente leitura** durante a construção do `Sge-backbone`. Todas as divergências, suposições e pontos de atenção identificados durante a leitura completa do código-fonte do React estão listados abaixo para eventual alinhamento futuro no frontend.

---

## 1. Fluxo de Cadastro + Confirmação de E-mail Obrigatória (Impacto Alto)
- **Situação atual no front** (`src/features/auth/pages/RegisterPage.tsx`, linhas 54–84):
  Logo após `authService.registerStudent(...)` ou `authService.registerTeacher(...)`, o frontend chama imediatamente `loginWithCredentials(values.email, values.password)` e redireciona o usuário para o painel logado. Além disso, não há página nem serviço no front para `POST /api/auth/confirm-email` e `POST /api/auth/resend-confirmation`.
- **Comportamento seguro da API (`Sge-backbone`)**:
  Novos usuários nascem com `emailConfirmed = false` e recebem um e-mail via Resend contendo o link de confirmação (`${FRONTEND_URL}/confirmar-email?token=...`). O login (`POST /api/auth/login`) bloqueia usuários com `emailConfirmed == false` retornando `403 Forbidden` (`"Confirme seu e-mail antes de acessar o sistema."`).
- **Ajuste necessário no front**:
  1. Remover a chamada automática de `loginWithCredentials` em `RegisterPage.tsx` e redirecionar para uma tela informativa ("Verifique seu e-mail institucional").
  2. Adicionar rota `/confirmar-email` (`ConfirmEmailPage.tsx`) que lê `?token=...` da URL e chama `POST /api/auth/confirm-email`.
  3. Adicionar ação/botão de reenvio chamando `POST /api/auth/resend-confirmation` (`{ email }`).

---

## 2. Bootstrap Público de Administrador vs. Admin Semeado via Ambiente (Impacto Alto — Segurança)
- **Situação atual no front** (`src/features/auth/pages/LoginPage.tsx`, linhas 76–103 e `authService.ts`):
  Ao entrar em `/login/admin`, o frontend chama `GET /api/auth/admin-bootstrap-status`; se `requiresSetup === true`, renderiza um formulário público que envia `POST /api/auth/admin-bootstrap` para criar um Administrador sem autenticação prévia.
- **Comportamento seguro da API (`Sge-backbone`)**:
  Em produção, criar um Administrador por endpoint público é risco crítico de tomada de privilégio caso o banco seja reinicializado. O Administrador inicial passa a ser criado no seed inicial via variáveis de ambiente (`SEED_ADMIN_EMAIL` e `SEED_ADMIN_PASSWORD`).
- **Mitigação imediata na API**:
  O endpoint `GET /api/auth/admin-bootstrap-status` é mantido retornando `{ "requiresSetup": false, "hasPasscodeLogin": false }`, fazendo o `LoginPage.tsx` exibir diretamente o formulário de login normal.
- **Ajuste futuro no front**:
  Remover `getAdminBootstrapStatus`, `bootstrapAdmin`, `adminBootstrapSchema` e o fluxo `showAdminSetupForm` de `LoginPage.tsx` e `AuthContext.tsx`.

---

## 3. Envelope `ApiResponse<T>` vs. `ProblemDetails` RFC 7807 (Impacto Alto)
- **Situação atual no front** (`src/shared/api/httpClient.ts`, linhas 120–145):
  O cliente HTTP exige `{ success: boolean, message: string | null, data: T, errors: string[] | null }` em todas as respostas JSON. Caso uma resposta `400`/`422`/`500` venha no formato RFC 7807 puro (`{ title, status, detail, errors: { Campo: [...] } }`), `data.success` será `undefined` e `httpClient.ts` perderá os detalhes de validação ou exibirá mensagem genérica.
- **Estratégia adotada no `Sge-backbone`**:
  O `Sge-backbone` manterá o envelope `ApiResponse<T>` esperado pelo front em todas as respostas (sucesso e erro), traduzindo erros de validação do FluentValidation e exceções globais para `{ success: false, message, data: null, errors: string[] }`.
- **Ajuste futuro opcional no front**:
  Caso deseje adotar RFC 7807 (`application/problem+json`) nativo em erros, atualizar `httpClient.ts` para ler `title`/`detail`/`errors` (dicionário por campo) quando `!response.ok`.

---

## 4. Nomenclatura de Rotas: Inglês (`/events`, `/registrations`, `/certificates`) vs. Português (`/admin/*`, `/perfil`) (Impacto Médio)
- **Situação atual no front**:
  Os services `eventsService.ts`, `registrationsService.ts`, `attendanceService.ts`, `qrcodeService.ts` e `certificatesService.ts` chamam rotas em inglês (`/api/events`, `/api/registrations`, `/api/attendance`, `/api/certificates`), enquanto `adminService.ts` chama rotas em português (`/api/admin/metricas`, `/api/admin/usuarios`, `/api/admin/eventos`, `/api/admin/certificados`, `/api/admin/auditoria`).
- **Decisão adotada no `Sge-backbone`**:
  O front manda: os controllers principais exporão exatamente `/api/auth`, `/api/events`, `/api/registrations`, `/api/attendance`, `/api/certificates`, `/api/perfil` e `/api/admin/*` para funcionar sem alterar uma linha do frontend.
- **Ajuste futuro opcional no front**:
  Se no futuro desejar unificar 100% das rotas em português (`/api/eventos`, `/api/inscricoes`, `/api/certificados`), basta atualizar os 5 arquivos `src/features/*/services/*.ts`.

---

## 5. Paginação na Listagem de Eventos (`GET /api/events`) (Impacto Médio)
- **Situação atual no front** (`src/features/eventos/services/eventsService.ts`, linha 76):
  `eventsService.getEvents()` espera `RawEventDto[]` (um array direto no campo `data`), sem paginação na UI (`StudentEventsPage.tsx`, `TeacherManagePage.tsx`).
- **Comportamento da API (`Sge-backbone`)**:
  Para não quebrar o front atual, `GET /api/events` aceita `page` e `pageSize` opcionais e retorna `EventDto[]` em `data`, enviando metadados de paginação nos cabeçalhos HTTP (`X-Total-Count`, `X-Page`, `X-Page-Size`).
- **Ajuste recomendado no front**:
  Atualizar `eventsService.getEvents()` para consumir `PaginatedResult<EventItem>` (`{ items, total, page, pageSize }`) — seguindo o mesmo padrão já usado em `adminService.getUsers()` — e adicionar controles de paginação em `StudentEventsPage.tsx` e `TeacherManagePage.tsx`.

---

## 6. Edição de Perfil e Troca de Senha (`/api/perfil`) (Impacto Baixo)
- **Situação atual no front** (`src/features/perfil/pages/ProfilePage.tsx`):
  A tela de perfil exibe apenas leitura dos dados do usuário em memória e um botão de logout; não existem formulários nem chamadas para atualizar nome/matrícula/SIAPE ou trocar senha.
- **Comportamento da API (`Sge-backbone`)**:
  O backend implementará `GET /api/perfil`, `PUT /api/perfil` e `PATCH /api/perfil/senha` completos e validados.
- **Ajuste futuro no front**:
  Criar `profileService.ts` e formulários em `ProfilePage.tsx` consumindo `PUT /api/perfil` e `PATCH /api/perfil/senha` (atualizando o usuário no `AuthContext`).

---

## 7. Regra Visual de Permissão vs. Ownership Real no Backend (`can()`) (Impacto Médio — Segurança)
- **Situação atual no front** (`src/shared/config/roles.ts`, linhas 155–161):
  ```ts
  if (
    resource?.ownerId &&
    user.role === 'Professor' &&
    (permission === 'evento:editar' || permission === 'evento:excluir')
  ) {
    return resource.ownerId === user.id || user.role === 'Professor';
  }
  ```
  A expressão `|| user.role === 'Professor'` faz a UI exibir botões de **Editar** e **Excluir** para qualquer Professor, mesmo em eventos criados por outro docente.
- **Comportamento seguro da API (`Sge-backbone`)**:
  O backend aplicará verificação estrita de ownership: apenas o `Professor` criador (`organizador_id == userId`) ou um `Administrador` pode editar/excluir o evento, gerenciar QR Code/presenças ou emitir certificados dele (demais professores recebem `403 Forbidden`).
- **Ajuste recomendado no front**:
  Corrigir a linha 160 de `src/shared/config/roles.ts` para `return resource.ownerId === user.id;` e filtrar em `TeacherManagePage.tsx` / `AttendancePage.tsx` / `TeacherQrCodePage.tsx` / `CertificatesPage.tsx` apenas os eventos do docente logado (exceto quando `Administrador`).

---

## 8. Link de Redefinição de Senha e Check-in via QR Code (`VITE_PUBLIC_APP_URL`) (Impacto Baixo)
- **Situação atual no front**:
  - `ResetPasswordPage.tsx` lê `?token=...` na rota `/reset-password`.
  - `TeacherQrCodePage.tsx` gera o QR apontando para `${VITE_PUBLIC_APP_URL || window.location.origin}/aluno/check-in?token=${token}`.
- **Alinhamento no `Sge-backbone`**:
  O backend usará `FRONTEND_URL` (variável de ambiente) para montar os links nos e-mails do Resend:
  - Reset de senha: `${FRONTEND_URL}/reset-password?token={rawToken}`
  - Confirmação de e-mail: `${FRONTEND_URL}/confirmar-email?token={rawToken}`

---

## 9. Campo `workload` (Carga Horária) como String vs. Numérico (Impacto Baixo)
- **Situação atual no front** (`src/features/eventos/schemas/eventSchema.ts`, linha 13):
  O usuário digita texto livre (`"20 horas"`, `"4 horas"`).
- **Estratégia adotada no `Sge-backbone`**:
  O DTO aceita `workload` como string (`"20 horas"`) e armazena tanto a string exibida (`carga_horaria`) quanto o valor inteiro extraído em horas (`carga_horaria_horas`, `CHECK > 0`) para cálculos/relatórios, validando no FluentValidation que haja um valor numérico positivo válido.
- **Ajuste futuro opcional no front**:
  Trocar o input de `workload` por número inteiro em horas (`number >= 1`) e formatar `"{n} horas"` na exibição.

---

## 10. Uso de `httpDownloadBlob` e Tratamento de Erro JSON no Download de PDF (Impacto Baixo)
- **Situação atual no front** (`src/shared/api/httpClient.ts`, linhas 177–184):
  Quando `GET /api/certificates/{id}/download` retorna `403`, `404` ou `409`, `httpDownloadBlob` lê apenas `response.status` sem parsear o JSON de erro (`message`).
- **Alinhamento**:
  O backend responderá `403`/`404`/`409` com `ApiResponse` JSON padrão; futuramente `httpDownloadBlob` pode ler `data.message` antes de lançar `ApiError`.

---

## 11. Limpeza de Modo Mock / Cookies em Desenvolvimento Local (Impacto Baixo)
- Para integrar com o `Sge-backbone` real:
  - Definir `VITE_USE_MOCK=false` e apontar o proxy do Vite (`/api` -> `https://localhost:5001` ou `http://localhost:5000`) ou `VITE_API_BASE_URL` com CORS devidamente configurado.
  - Usar proxy na mesma origem em desenvolvimento evita bloqueios de cookie `SameSite=None; Secure` em navegadores caso o backend local rode em HTTP puro.

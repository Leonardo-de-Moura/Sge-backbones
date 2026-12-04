# Contrato de API — Sge-backbone (SGE-IFCE)

> **Documento gerado no Passo 0 (Leitura do Frontend)** a partir da inspeção integral de `src/shared/api/httpClient.ts`, `src/features/*/services/*.ts`, `src/features/*/types/*.ts`, `src/features/*/schemas/*.ts`, `src/shared/config/roles.ts` e `docs/CONTRATO_ADMIN.md`.

---

## 1. Visão Geral, Convenções e Segurança

### 1.1 Base URL e Transporte
- **Base URL**: `/api` (o frontend usa `VITE_API_BASE_URL || VITE_BASE_URL || '/api'`).
- **Health Check**: `GET /health` (fora do prefixo `/api`, retorno `200 OK`).
- **Content-Type**: `application/json; charset=utf-8` (exceto download de PDF em `application/pdf`).
- **Credentials**: O frontend envia `credentials: 'include'` em todas as requisições (`fetch`), esperando que o Refresh Token trafegue via cookie `HttpOnly`.

### 1.2 Envelope de Resposta Padrão (`ApiResponse<T>`)
O `httpClient.ts` do frontend exige o envelope abaixo tanto para sucesso (`2xx`) quanto para erro (`4xx`/`5xx`):

```json
{
  "success": true,
  "message": null,
  "data": {},
  "errors": null
}
```

Em caso de erro (`400`, `401`, `403`, `404`, `409`, `422`, `423`, `429`, `500`):
```json
{
  "success": false,
  "message": "Mensagem resumida amigável ao usuário.",
  "data": null,
  "errors": [
    "Detalhe do erro ou validação de campo."
  ]
}
```
> **Nota sobre RFC 7807 (`ProblemDetails`)**: O middleware global da API `.NET` tratará exceções e falhas de validação com rastreamento via `CorrelationId`/Serilog e converterá as respostas HTTP de erro para o envelope `ApiResponse<object>` acima para preservar 100% de compatibilidade com `httpClient.ts` (detalhes em `AJUSTES_FRONTEND.md`).

### 1.3 Autenticação, Refresh Token e Hierarquia de Papéis (RBAC)
- **Access Token**: JWT Bearer (`HS256`), curta duração (`15 min` recomendados; `expiresAt` em ISO-8601 UTC no body). Enviado no header `Authorization: Bearer <token>`.
- **Claims mínimas do JWT**: `sub` (`Usuario.Id` Guid), `email`, `role` (`"Aluno" | "Professor" | "Administrador"`), `name`, `jti`, `iat`, `exp`.
- **Refresh Token**: String opaca CSPRNG (256 bits) armazenada **apenas em hash SHA-256** no PostgreSQL (`refresh_tokens`), enviada ao browser no cookie `sge_refresh` (`HttpOnly; Secure; SameSite=None; Partitioned; Path=/`).
  - **Rotação**: Cada `POST /api/auth/refresh` invalida o refresh token atual e emite um novo par (JWT + novo cookie `sge_refresh`).
  - **Detecção de reuso**: Reapresentação de refresh token já revogado/usado revoga toda a família de tokens daquela sessão e retorna `401 Unauthorized`.
- **Hierarquia de Papéis**:
  - `Administrador` (nível 3) > `Professor` (nível 2) > `Aluno` (nível 1).
  - Políticas de autorização cumulativas (`AlunoOrAbove`, `ProfessorOrAbove`, `AdminOnly`).
- **Propriedade / Anti-IDOR**:
  - Endpoints de gestão de evento (`PUT/DELETE /api/events/{id}`, `/qrcode`, `/attendance/*`, `/certificates/issue`) exigem que o usuário seja **dono do evento (`organizador_id == userId`)** OU possua papel `Administrador`.
  - Endpoints do usuário (`/registrations/{id}/ticket`, `/registrations/{id}/cancel`, `/certificates/{id}/download`) exigem que o usuário seja **dono do recurso** OU `Administrador` (para download de certificado, também o organizador do evento).

### 1.4 Códigos HTTP Globais
| Código | Significado no SGE-IFCE |
|---|---|
| `200 OK` | Operação concluída com retorno no `data` (ou `null`) |
| `201 Created` | Recurso criado (`register/*`, `POST /events`, `POST /registrations`) |
| `400 Bad Request` | Erro de validação (FluentValidation) ou regra de entrada (ex.: sem vagas, e-mail inválido) |
| `401 Unauthorized` | Token ausente/expirado/inválido, credenciais inválidas ou refresh token inválido |
| `403 Forbidden` | Papel insuficiente, violação de ownership (IDOR), conta desativada ou e-mail não confirmado |
| `404 Not Found` | Recurso inexistente ou soft-deleted |
| `409 Conflict` | Conflito de negócio/estado (e-mail duplicado, matrícula/SIAPE duplicado, inscrição duplicada, auto-rebaixamento/auto-desativação de admin, concorrência otimista) |
| `423 Locked` | Conta temporariamente bloqueada por excesso de tentativas falhas de login |
| `429 Too Many Requests` | Rate limiting excedido (`AspNetCoreRateLimit`) |

---

## 2. Especificação Completa dos Endpoints

### 2.0 Health Check
| Método | Rota | Auth | Response (`200`) |
|---|---|---|---|
| `GET` | `/health` | Anônimo | `{ "status": "ok", "service": "sge-backbone", "database": "healthy" }` |

---

### 2.1 Autenticação e Sessão (`/api/auth`)

#### `POST /api/auth/register/student`
- **Auth**: Anônimo (Rate Limit estrito)
- **Request**:
```json
{
  "name": "Maria Clara Oliveira",
  "email": "maria.clara@aluno.ifce.edu.br",
  "matricula": "202410450012",
  "password": "SenhaForte123",
  "confirmPassword": "SenhaForte123"
}
```
- **Response (`201 Created`)** (`data: UserDto`):
```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "name": "Maria Clara Oliveira",
  "email": "maria.clara@aluno.ifce.edu.br",
  "role": "Aluno",
  "matricula": "202410450012",
  "siape": null,
  "avatarUrl": null,
  "isActive": true,
  "emailConfirmed": false,
  "createdAt": "2026-12-03T18:00:00.000Z"
}
```
- **Comportamento**: Cria usuário com papel `Aluno`, senha hash BCrypt (cost >= 12), gera token de confirmação de e-mail (hash SHA-256 em `tokens_email`) e envia link via Brevo.
- **Erros**: `400` (validação FluentValidation), `409` (e-mail ou matrícula já cadastrados), `429`.

#### `POST /api/auth/register/teacher`
- **Auth**: Anônimo (Rate Limit estrito)
- **Request**:
```json
{
  "name": "Prof. Dr. Carlos Eduardo Lima",
  "email": "carlos.lima@ifce.edu.br",
  "siape": "1842910",
  "password": "SenhaForte123",
  "confirmPassword": "SenhaForte123"
}
```
- **Response (`201 Created`)**: `UserDto` com `role: "Professor"`, `siape: "1842910"`, `emailConfirmed: false`.
- **Erros**: `400`, `409` (e-mail ou SIAPE já cadastrados), `429`.

#### `POST /api/auth/confirm-email` *(Novo no backend para fluxo seguro)*
- **Auth**: Anônimo
- **Request**: `{ "token": "<token-opaco-do-email>" }`
- **Response (`200 OK`)**: `data: { "email": "usuario@ifce.edu.br", "role": "Aluno" }`, `message: "E-mail confirmado com sucesso."`. O frontend usa o papel para abrir o portal correto e pré-preenche o e-mail; a pessoa ainda informa a senha para entrar.
- **Erros**: `400` (token expirado/já utilizado), `404` (token inválido).

#### `POST /api/auth/confirmation-email` *(Solicita um link de confirmação)*
- **Auth**: Anônimo (Rate Limit estrito)
- **Request**: `{ "email": "usuario@ifce.edu.br" }`
- **Response (`200 OK`)**: `data: null`, `message: "Se o cadastro existir e estiver pendente, enviaremos um novo e-mail de confirmação."` *(anti-enumeração)*.

#### `POST /api/auth/login`
- **Auth**: Anônimo (Rate Limit estrito + Lockout após falhas consecutivas)
- **Request**:
```json
{
  "email": "maria.clara@aluno.ifce.edu.br",
  "password": "SenhaForte123",
  "portalRole": "Aluno"
}
```
*(Nota: `portalRole` é opcional; quando informado pelo portal de login, pode ser validado para evitar confusão de portal ou respeitar a hierarquia conforme política configurada — por padrão `Administrador` e `Professor` autenticam com suas próprias credenciais sem backdoor).*
- **Response (`200 OK`)** + Cookie `sge_refresh`:
```json
{
  "token": "eyJhbGciOiJIUzI1NiIs...",
  "expiresAt": "2026-12-03T18:15:00.000Z",
  "user": {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "name": "Maria Clara Oliveira",
    "email": "maria.clara@aluno.ifce.edu.br",
    "role": "Aluno",
    "matricula": "202410450012",
    "siape": null,
    "avatarUrl": null,
    "isActive": true,
    "emailConfirmed": true,
    "createdAt": "2026-12-03T18:00:00.000Z"
  }
}
```
- **Erros**: `400`, `401` ("E-mail ou senha incorretos."), `403` (conta inativa ou e-mail não confirmado), `423` (bloqueado temporariamente após N tentativas), `429`.

#### `POST /api/auth/refresh`
- **Auth**: Cookie `sge_refresh`
- **Request**: Body vazio (`credentials: 'include'`)
- **Response (`200 OK`)**: `{ token, expiresAt, user }` + novo cookie `sge_refresh` rotacionado.
- **Erros**: `401` (cookie ausente, token expirado/revogado/reutilizado, usuário inativo).

#### `POST /api/auth/logout`
- **Auth**: Autenticado ou Cookie `sge_refresh`
- **Response (`200 OK`)**: `data: null` + revoga refresh token no banco + limpa cookie `sge_refresh` (`Max-Age=0`).

#### `POST /api/auth/forgot-password`
- **Auth**: Anônimo (Rate Limit estrito)
- **Request**: `{ "email": "usuario@ifce.edu.br" }`
- **Response (`200 OK`)**: `data: null`, `message: "Se o e-mail estiver cadastrado, você receberá instruções para redefinir sua senha."` *(sempre 200 — anti-enumeração)*.

#### `POST /api/auth/reset-password`
- **Auth**: Anônimo
- **Request**: `{ "token": "<token-opaco>", "newPassword": "...", "confirmPassword": "..." }`
- **Response (`200 OK`)**: `data: null`, `message: "Senha redefinida com sucesso."` + revoga todas as sessões/refresh tokens ativos do usuário.
- **Erros**: `400` (validação/token expirado/usado), `404` (token inválido).

#### `GET /api/auth/profile`
- **Auth**: Autenticado (`AlunoOrAbove`)
- **Response (`200 OK`)**: `UserDto` do usuário autenticado.
- **Erros**: `401`.

#### `GET /api/auth/admin-bootstrap-status` *(Compatibilidade com tela `/login/admin`)*
- **Auth**: Anônimo
- **Response (`200 OK`)**: `{ "requiresSetup": false, "hasPasscodeLogin": false }`
- *(Segurança: Na API `.NET`, o Administrador inicial é semeado via variáveis `SEED_ADMIN_EMAIL` e `SEED_ADMIN_PASSWORD`; portanto não há criação pública de Admin via API).*

---

### 2.2 Perfil do Usuário (`/api/perfil`)

#### `GET /api/perfil`
- **Auth**: Autenticado (`AlunoOrAbove`)
- **Response (`200 OK`)**: `UserDto`

#### `PUT /api/perfil`
- **Auth**: Autenticado (`AlunoOrAbove`)
- **Request**:
```json
{
  "name": "Maria Clara Oliveira",
  "matricula": "202410450012",
  "siape": null,
  "avatarUrl": "https://..."
}
```
*(Regra: `role`, `isActive` e `emailConfirmed` jamais podem ser alterados por este endpoint.)*
- **Response (`200 OK`)**: `UserDto` atualizado.
- **Erros**: `400`, `401`, `409` (conflito de matrícula/SIAPE).

#### `PATCH /api/perfil/senha`
- **Auth**: Autenticado (`AlunoOrAbove`)
- **Request**:
```json
{
  "currentPassword": "SenhaAtual123",
  "newPassword": "NovaSenha456",
  "confirmPassword": "NovaSenha456"
}
```
- **Response (`200 OK`)**: `data: null` (e revoga demais refresh tokens antigos opcionalmente).
- **Erros**: `400`, `401` (senha atual incorreta).

---

### 2.3 Eventos (`/api/events`)

#### `GET /api/events`
- **Auth**: Anônimo ou Autenticado
- **Query Params**: `?search=&category=&modality=&status=&page=&pageSize=`
- **Response (`200 OK`)**: `EventDto[]` *(array direto conforme esperado por `eventsService.ts`; cabeçalhos opcionais `X-Total-Count`, `X-Page`, `X-Page-Size` quando paginação for informada)*:
```json
[
  {
    "id": "11111111-1111-1111-1111-111111111111",
    "title": "Semana de Tecnologia e Inovação do IFCE Cedro",
    "description": "Ciclo de palestras...",
    "category": "Congresso",
    "modality": "Presencial",
    "startDate": "2026-10-20T08:00:00.000Z",
    "endDate": "2026-10-22T18:00:00.000Z",
    "dayMonth": "20 OUT",
    "workload": "20 horas",
    "location": "Auditório Principal - Campus Cedro",
    "totalSlots": 120,
    "enrolledSlots": 84,
    "status": "Aberto",
    "imageUrl": null,
    "organizerId": "...",
    "organizerName": "Prof. Dr. Carlos Eduardo Lima",
    "organizerEmail": "carlos.lima@ifce.edu.br",
    "activities": [
      {
        "id": "...",
        "title": "Abertura: Inteligência Artificial",
        "time": "08:30 - 10:00",
        "speaker": "Prof. Dr. Carlos Eduardo Lima",
        "location": "Auditório Principal"
      }
    ]
  }
]
```

#### `GET /api/events/{id}`
- **Auth**: Anônimo ou Autenticado
- **Response (`200 OK`)**: `EventDto` completo (com `activities[]`).
- **Erros**: `404`.

#### `GET /api/events/dashboard/stats`
- **Auth**: `ProfessorOrAbove` (`Professor` vê métricas dos próprios eventos; `Administrador` vê métricas globais)
- **Response (`200 OK`)**:
```json
{
  "eventsUnderManagement": 3,
  "activeEventsCount": 3,
  "totalEnrolledCount": 227,
  "todayNewEnrolledCount": 4,
  "confirmedAttendancePercentage": 85,
  "issuedCertificatesCount": 12,
  "pendingCertificatesCount": 3
}
```
- **Erros**: `401`, `403`.

#### `POST /api/events`
- **Auth**: `ProfessorOrAbove`
- **Request**:
```json
{
  "title": "Minicurso de C# e .NET 6",
  "description": "Construção de APIs seguras com PostgreSQL.",
  "category": "Minicurso",
  "modality": "Presencial",
  "startDate": "2026-11-20T08:00:00.000Z",
  "endDate": "2026-11-20T12:00:00.000Z",
  "workload": "4 horas",
  "location": "Laboratório 01 - Campus Cedro",
  "totalSlots": 40,
  "dayMonth": "20 NOV"
}
```
- **Response (`201 Created`)**: `EventDto` (define `organizerId` pelo `sub` do JWT, nunca pelo body).
- **Erros**: `400`, `401`, `403`.

#### `PUT /api/events/{id}`
- **Auth**: `Professor` (somente dono: `organizador_id == sub`) ou `Administrador`
- **Request**: Campos atualizáveis (`title`, `description`, `category`, `modality`, `startDate`, `endDate`, `workload`, `location`, `totalSlots`, `dayMonth?`, `status?`).
- **Regras**: Não permite reduzir `totalSlots` abaixo de `enrolledSlots` (`409 Conflict`).
- **Response (`200 OK`)**: `EventDto`.
- **Erros**: `400`, `401`, `403`, `404`, `409`.

#### `DELETE /api/events/{id}`
- **Auth**: `Professor` (somente dono) ou `Administrador`
- **Regra**: Soft delete (`excluido_em = UTC_NOW`); impede exclusão se houver certificados válidos emitidos (ou exige cancelamento prévio conforme regra — retorna `409` se houver certificados emitidos quando chamado por Professor).
- **Response (`200 OK`)**: `data: null`.
- **Erros**: `401`, `403`, `404`, `409`.

#### `GET /api/events/{eventId}/qrcode`
- **Auth**: `Professor` (somente dono do evento) ou `Administrador`
- **Response (`200 OK`)**:
```json
{
  "eventId": "...",
  "eventTitle": "Semana de Tecnologia...",
  "token": "TOKEN_CSPRNG",
  "generatedAt": "2026-12-03T18:00:00.000Z",
  "expiresAt": "2026-12-04T18:00:00.000Z",
  "isActive": true
}
```
- **Erros**: `401`, `403`, `404` (evento inexistente ou nenhum QR Code ativo).

#### `POST /api/events/{eventId}/qrcode`
- **Auth**: `Professor` (somente dono do evento) ou `Administrador`
- **Request**: `{ "forceGenerate": false }`
- **Response (`200 OK`)**: `EventQrCodeDto` (se já houver QR ativo e `forceGenerate == false`, retorna o atual; caso contrário desativa os anteriores e cria novo com expiração de 24h).
- **Erros**: `401`, `403`, `404`.

---

### 2.4 Inscrições (`/api/registrations`)

#### `POST /api/registrations`
- **Auth**: Autenticado (`AlunoOrAbove`)
- **Request**: `{ "eventId": "<uuid>" }`
- **Regras**:
  - Evento deve existir e estar com `status == "Aberto"` e `vagas_ocupadas < total_vagas`.
  - Controle de concorrência otimista (`xmin`) para garantir que `vagas_ocupadas` nunca exceda `total_vagas`.
  - Impede duplicidade ativa (`(usuario_id, evento_id) WHERE status <> 'cancelado'`).
  - Se `vagas_ocupadas == total_vagas` após o incremento, atualiza `evento.status = "Esgotado"`.
- **Response (`201 Created`)**:
```json
{
  "id": "...",
  "eventId": "...",
  "eventTitle": "Semana de Tecnologia...",
  "date": "20/10/2026",
  "status": "confirmado",
  "ticketCode": "IFCE-2026-A9C4E1"
}
```
- **Erros**: `400` (sem vagas / evento encerrado ou cancelado), `401`, `404`, `409` (já inscrito ou conflito de vaga).

#### `GET /api/registrations/my`
- **Auth**: Autenticado (`AlunoOrAbove`)
- **Response (`200 OK`)**: `RegistrationDto[]` do usuário autenticado.

#### `GET /api/registrations/{id}/ticket`
- **Auth**: Dono da inscrição ou `Administrador`
- **Response (`200 OK`)**:
```json
{
  "id": "...",
  "organizer": "IFCE - Campus Cedro",
  "year": "2026",
  "eventTitle": "Semana de Tecnologia...",
  "eventDescription": "Ciclo de palestras...",
  "date": "20/10/2026",
  "time": "08:00 às 18:00",
  "location": "Auditório Principal - Campus Cedro",
  "statusLabel": "Confirmado",
  "ticketNumber": "IFCE-2026-A9C4E1",
  "participantName": "Maria Clara Oliveira",
  "participantMatricula": "202410450012"
}
```
- **Erros**: `401`, `403`, `404`.

#### `PATCH /api/registrations/{id}/cancel`
- **Auth**: Dono da inscrição ou `Administrador`
- **Regras**:
  - Altera `status = "cancelado"`, decrementa `vagas_ocupadas` no evento (e se estava `"Esgotado"`, volta para `"Aberto"` se não encerrado/cancelado).
  - Não permite cancelar se já houver certificado emitido (`409 Conflict`).
- **Response (`200 OK`)**: `RegistrationDto` com `status: "cancelado"`.
- **Erros**: `401`, `403`, `404`, `409`.

---

### 2.5 Frequência / Presenças (`/api/attendance`)

#### `GET /api/attendance/event/{eventId}`
- **Auth**: `Professor` (dono do evento) ou `Administrador`
- **Response (`200 OK`)** (`ParticipantAttendanceDto[]`, usando o `id` da inscrição ativa):
```json
[
  {
    "id": "<inscricao-uuid>",
    "name": "Maria Clara Oliveira",
    "email": "maria.clara@aluno.ifce.edu.br",
    "matricula": "202410450012",
    "status": "presente",
    "avatarUrl": null,
    "certificateIssued": true
  }
]
```
- **Erros**: `401`, `403`, `404`.

#### `PATCH /api/attendance/{id}`
- **Auth**: `Professor` (dono do evento vinculado à inscrição) ou `Administrador`
- **Request**: `{ "status": "presente" | "ausente" | "pendente" }`
- **Response (`200 OK`)**: `ParticipantAttendanceDto` atualizado.
- **Erros**: `400`, `401`, `403`, `404`.

#### `POST /api/attendance/bulk`
- **Auth**: `Professor` (dono do `eventId`) ou `Administrador`
- **Request**:
```json
{
  "eventId": "<uuid>",
  "attendances": [
    { "id": "<inscricao-uuid>", "status": "presente" }
  ]
}
```
- **Response (`200 OK`)**: `data: null`, `message: "Presenças atualizadas."`.
- **Erros**: `400`, `401`, `403`, `404`.

#### `POST /api/attendance/check-in`
- **Auth**: Autenticado (`AlunoOrAbove`)
- **Request**:
```json
{
  "token": "TOKEN_QR_CODE",
  "name": "Maria Clara Oliveira",
  "email": "maria.clara@aluno.ifce.edu.br"
}
```
- **Regras**:
  - Valida QR ativo e não expirado (`expira_em > UTC_NOW`).
  - Valida correspondência entre usuário autenticado e inscrição confirmada no evento.
  - Marca `status_presenca = 'presente'` e `checkin_em = UTC_NOW`. Idempotente (`alreadyRegistered: true` se já presente).
- **Response (`200 OK`)**:
```json
{
  "eventId": "...",
  "eventTitle": "Semana de Tecnologia...",
  "status": "presente",
  "checkedInAt": "2026-12-03T18:05:00.000Z",
  "alreadyRegistered": false
}
```
- **Erros**: `400`, `401`, `403` (sem inscrição confirmada), `404` (QR inválido/expirado).

---

### 2.6 Certificados (`/api/certificates`)

#### `GET /api/certificates/my`
- **Auth**: Autenticado (`AlunoOrAbove`)
- **Response (`200 OK`)**: `CertificateItemDto[]` (somente `status == "Valido"` do usuário autenticado).

#### `GET /api/certificates/validate/{code}`
- **Auth**: Anônimo (Público)
- **Response (`200 OK`)**:
```json
{
  "valid": true,
  "validationCode": "IFCE-CED-2026-CERT-8F4A92",
  "participantName": "Maria Clara Oliveira",
  "eventTitle": "Semana de Tecnologia...",
  "workload": "20 horas",
  "issueDate": "23/10/2026",
  "institution": "Instituto Federal do Ceará (IFCE) - Campus Cedro"
}
```
- **Erros**: `404` (código inexistente ou certificado revogado).

#### `POST /api/certificates/issue`
- **Auth**: `Professor` (dono do evento) ou `Administrador`
- **Request**:
```json
{
  "eventId": "<uuid>",
  "attendanceIds": ["<inscricao-uuid>"]
}
```
*(Se `attendanceIds` omitido/vazio, emite para todos com `status_presenca == "presente"` que ainda não tenham certificado válido.)*
- **Regra**: Só emite para inscrições com presença confirmada (`status_presenca == "presente"`). Código de validação único e não sequencial gerado via CSPRNG.
- **Response (`200 OK`)**: `{ "totalIssued": 1, "issuedCodes": ["IFCE-CED-2026-CERT-9B12E4"] }`.
- **Erros**: `400`, `401`, `403`, `404`.

#### `GET /api/certificates/{id}/download`
- **Auth**: Dono do certificado, Professor dono do evento ou `Administrador`
- **Response (`200 OK`)**: Binário PDF (`Content-Type: application/pdf`, `Content-Disposition: attachment; filename="certificado-{id}.pdf"`).
- **Erros**: `401`, `403`, `404`, `409` (certificado revogado).

---

### 2.7 Administração (`/api/admin/*`) — Exclusivo `Administrador`

Todas as rotas exigem `AdminOnly` (`401` sem JWT válido, `403` se papel < `Administrador`) e registram entrada na tabela `audit_logs`.

| Método | Rota | Query / Body | Response (`data`) | Erros especiais |
|---|---|---|---|---|
| `GET` | `/api/admin/metricas` | `-` | `AdminMetricsDto` | `401`, `403` |
| `GET` | `/api/admin/usuarios` | `?search=&role=&status=&page=1&pageSize=10` | `PaginatedResult<AdminUserSummaryDto>` | `401`, `403` |
| `GET` | `/api/admin/usuarios/{id}` | `-` | `AdminUserSummaryDto` | `401`, `403`, `404` |
| `PATCH` | `/api/admin/usuarios/{id}/papel` | `{ role }` | `AdminUserSummaryDto` | `400`, `404`, `409` (auto-rebaixamento ou último admin ativo) |
| `PATCH` | `/api/admin/usuarios/{id}/status` | `{ isActive }` | `AdminUserSummaryDto` | `400`, `404`, `409` (auto-desativação ou último admin ativo) |
| `POST` | `/api/admin/usuarios/{id}/confirmation-email` | `{}` | `{ sentTo, sentAt }` | `404`, `409` (já confirmado) |
| `GET` | `/api/admin/eventos` | `?search=&status=` | `AdminEventItemDto[]` | `401`, `403` |
| `PUT` | `/api/admin/eventos/{id}` | `UpdateEventRequest` | `AdminEventItemDto` | `400`, `404`, `409` |
| `PATCH` | `/api/admin/eventos/{id}/cancelar` | `{ reason? }` | `AdminEventItemDto` | `404`, `409` |
| `DELETE` | `/api/admin/eventos/{id}` | `-` | `null` | `404`, `409` |
| `GET` | `/api/admin/certificados` | `?search=&status=` | `AdminCertificateItemDto[]` | `401`, `403` |
| `PATCH` | `/api/admin/certificados/{id}/revogar` | `{ reason? }` | `AdminCertificateItemDto` | `404` |
| `POST` | `/api/admin/certificados/{id}/reemitir` | `{}` | `AdminCertificateItemDto` | `404` |
| `GET` | `/api/admin/auditoria` | `?limit=50` (máx 100) | `AuditLogEntryDto[]` | `401`, `403` |

---

## 3. Tabela Consolidada: "Front espera x API entrega"

| Módulo | O que o Frontend espera (`src/`) | O que o `Sge-backbone` entrega | Status / Alinhamento |
|---|---|---|---|
| **Envelope HTTP** | `{ success, message, data, errors }` em 2xx e erros (`httpClient.ts`) | Envelope `ApiResponse<T>` padronizado para 2xx e erros (wrapper sobre exceções/validações) | Alinhado |
| **Auth — Refresh** | `POST /api/auth/refresh` usando cookie `HttpOnly` `sge_refresh`, retornando `{ token, expiresAt, user }` | Exatamente `POST /api/auth/refresh` com rotação em hash SHA-256 + detecção de reuso | Alinhado |
| **Auth — Cadastro** | `POST /api/auth/register/student` e `/teacher`, então mostra confirmação pendente | Cadastro cria usuário com `emailConfirmed: false` e envia e-mail via Brevo; login exige `emailConfirmed: true` | Alinhado |
| **Auth — Confirmação** | Página pública `/confirmar-email` lê `?token=...` e permite solicitar outro link | `POST /api/auth/confirm-email` e `POST /api/auth/confirmation-email` | Alinhado |
| **Auth — Admin Setup** | `GET /api/auth/admin-bootstrap-status` e `POST /api/auth/admin-bootstrap` | Admin inicial semeado por `SEED_ADMIN_EMAIL`/`SEED_ADMIN_PASSWORD`; `admin-bootstrap-status` retorna `requiresSetup: false` e bootstrap público desabilitado | **Divergência de segurança** (`AJUSTES_FRONTEND.md` #4) |
| **Perfil** | `GET /api/auth/profile` (somente leitura na UI atual) | Mantém `GET /api/auth/profile` + entrega `GET /api/perfil`, `PUT /api/perfil`, `PATCH /api/perfil/senha` | Alinhado + extensível |
| **Eventos — Rotas** | Chama `/api/events`, `/api/events/{id}`, `/api/events/dashboard/stats`, `/api/events/{id}/qrcode` | Expõe `/api/events/*` exatamente como o front consome | Alinhado (`AJUSTES_FRONTEND.md` #1) |
| **Eventos — Listagem** | `eventsService.getEvents()` espera `EventItem[]` plano em `data` | Retorna `EventItem[]` em `data` (com filtros e suporte opcional `page`/`pageSize` via headers `X-Total-Count`) | Compatível (`AJUSTES_FRONTEND.md` #5) |
| **Inscrições** | `/api/registrations`, `/my`, `/{id}/ticket`, `/{id}/cancel` | Expõe `/api/registrations/*` com controle otimista de vagas (`xmin`) e IDOR check | Alinhado |
| **Presenças & QR** | `/api/attendance/event/{eventId}`, `/{id}`, `/bulk`, `/check-in` | Expõe `/api/attendance/*` validando ownership do evento e inscrição confirmada | Alinhado |
| **Certificados** | `/api/certificates/my`, `/validate/{code}`, `/issue`, `/{id}/download` | Expõe `/api/certificates/*` exigindo presença confirmada, código CSPRNG não sequencial e PDF real validando ownership | Alinhado |
| **Admin** | `/api/admin/{metricas,usuarios,eventos,certificados,auditoria}` | Expõe exatamente todos os 14 endpoints de `/api/admin/*` conforme `CONTRATO_ADMIN.md` | Alinhado |

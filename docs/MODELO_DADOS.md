# Modelo de Dados e Dicionário — Sge-backbone (PostgreSQL 14+)

> **Documento gerado no Passo 0** após auditoria completa dos tipos, formulários e fluxos do frontend (`src/features/*/types/*.ts`, `src/shared/types/common.ts`, `docs/CONTRATO_ADMIN.md`).

---

## 1. Diagrama Entidade-Relacionamento (Mermaid)

```mermaid
erDiagram
    usuarios ||--o{ eventos : "organiza (Restrict)"
    usuarios ||--o{ inscricoes : "realiza (Restrict)"
    usuarios ||--o{ certificados : "recebe (Restrict)"
    usuarios ||--o{ certificados : "emite (Restrict)"
    usuarios ||--o{ refresh_tokens : "possui (Cascade)"
    usuarios ||--o{ tokens_email : "possui (Cascade)"
    usuarios ||--o{ audit_logs : "executa (SetNull)"
    usuarios ||--o{ qrcodes_evento : "gera (Restrict)"

    eventos ||--o{ atividades_evento : "contem (Cascade)"
    eventos ||--o{ inscricoes : "recebe (Restrict)"
    eventos ||--o{ qrcodes_evento : "possui (Cascade)"
    eventos ||--o{ certificados : "origina (Restrict)"

    inscricoes ||--o| certificados : "gera (Restrict)"

    usuarios {
        uuid id PK
        varchar nome
        varchar email UK "normalizado lowercase"
        varchar senha_hash
        varchar papel "CHECK Aluno|Professor|Administrador"
        varchar matricula UK "parcial WHERE matricula IS NOT NULL"
        varchar siape UK "parcial WHERE siape IS NOT NULL"
        varchar avatar_url
        boolean email_confirmado
        boolean ativo
        integer tentativas_falhas
        timestamptz bloqueado_ate
        timestamptz criado_em
        timestamptz atualizado_em
        timestamptz excluido_em
    }

    eventos {
        uuid id PK
        uuid organizador_id FK
        varchar titulo
        text descricao
        varchar categoria
        varchar modalidade "CHECK Presencial|Online|Hibrido"
        timestamptz data_inicio
        timestamptz data_fim
        varchar rotulo_dia_mes
        varchar carga_horaria
        integer carga_horaria_horas "CHECK > 0"
        varchar local
        integer total_vagas "CHECK > 0"
        integer vagas_ocupadas "CHECK >= 0"
        varchar status "CHECK Aberto|Esgotado|Encerrado|Cancelado"
        varchar motivo_cancelamento
        varchar imagem_url
        xid xmin "ConcurrencyToken"
        timestamptz criado_em
        timestamptz atualizado_em
        timestamptz excluido_em
    }

    atividades_evento {
        uuid id PK
        uuid evento_id FK
        varchar titulo
        varchar horario
        varchar palestrante
        varchar local
        integer ordem
    }

    inscricoes {
        uuid id PK
        uuid usuario_id FK
        uuid evento_id FK
        varchar status "CHECK confirmado|pendente|cancelado"
        varchar codigo_ticket UK
        varchar status_presenca "CHECK pendente|presente|ausente"
        timestamptz checkin_em
        xid xmin "ConcurrencyToken"
        timestamptz criado_em
        timestamptz atualizado_em
    }

    qrcodes_evento {
        uuid id PK
        uuid evento_id FK
        uuid criado_por_id FK
        varchar token UK "CSPRNG URL-safe"
        boolean ativo
        timestamptz expira_em
        timestamptz criado_em
    }

    certificados {
        uuid id PK
        uuid usuario_id FK
        uuid evento_id FK
        uuid inscricao_id FK UK
        uuid emitido_por_id FK
        varchar codigo_validacao UK "CSPRNG nao sequencial"
        varchar carga_horaria
        varchar status "CHECK Valido|Revogado"
        varchar motivo_revogacao
        timestamptz emitido_em
        timestamptz revogado_em
        timestamptz atualizado_em
    }

    refresh_tokens {
        uuid id PK
        uuid usuario_id FK
        uuid familia_id
        varchar token_hash UK "SHA-256 hex"
        varchar substituido_por_hash
        varchar ip_criacao
        varchar user_agent
        timestamptz expira_em
        timestamptz revogado_em
        timestamptz criado_em
    }

    tokens_email {
        uuid id PK
        uuid usuario_id FK
        varchar tipo "CHECK ConfirmacaoEmail|RedefinicaoSenha"
        varchar token_hash UK "SHA-256 hex"
        timestamptz expira_em
        timestamptz usado_em
        timestamptz criado_em
    }

    audit_logs {
        uuid id PK
        uuid ator_id FK
        varchar ator_nome
        varchar ator_email
        varchar acao
        varchar tipo_alvo
        varchar alvo_id
        varchar rotulo_alvo
        jsonb detalhes_json
        varchar ip_origem
        varchar correlation_id
        timestamptz criado_em
    }
```

---

## 2. Dicionário de Dados Completo

### 2.1 Tabela `usuarios`
Armazena contas de Alunos, Professores e Administradores (sem ASP.NET Identity).

| Coluna | Tipo PostgreSQL | Nulo | Restrições / Índices / Default | Descrição |
|---|---|---|---|---|
| `id` | `uuid` | Não | `PK` | Identificador único gerado pela aplicação/UUIDv4 |
| `nome` | `varchar(150)` | Não | `CHECK (length(trim(nome)) >= 3)` | Nome completo do usuário |
| `email` | `varchar(254)` | Não | `UNIQUE INDEX ux_usuarios_email` (`WHERE excluido_em IS NULL`) | E-mail institucional normalizado em lowercase/trim |
| `senha_hash` | `varchar(255)` | Não | `BCrypt` work factor >= 12 | Hash seguro da senha |
| `papel` | `varchar(20)` | Não | `CHECK (papel IN ('Aluno','Professor','Administrador'))` | Papel RBAC hierárquico |
| `matricula` | `varchar(40)` | Sim | `UNIQUE INDEX ux_usuarios_matricula` (`WHERE matricula IS NOT NULL AND excluido_em IS NULL`) | Matrícula discente |
| `siape` | `varchar(40)` | Sim | `UNIQUE INDEX ux_usuarios_siape` (`WHERE siape IS NOT NULL AND excluido_em IS NULL`) | Registro funcional SIAPE (docente/admin) |
| `avatar_url` | `varchar(500)` | Sim | - | URL opcional do avatar |
| `email_confirmado` | `boolean` | Não | `DEFAULT false` | Flag obrigatória para login |
| `ativo` | `boolean` | Não | `DEFAULT true` | Conta ativa ou desativada por Admin |
| `tentativas_falhas` | `integer` | Não | `DEFAULT 0 CHECK (tentativas_falhas >= 0)` | Contador para política de lockout |
| `bloqueado_ate` | `timestamptz` | Sim | - | Timestamp UTC de fim do bloqueio temporário |
| `criado_em` | `timestamptz` | Não | `DEFAULT now()` | Data de criação (UTC) |
| `atualizado_em` | `timestamptz` | Não | `DEFAULT now()` | Última atualização (UTC) |
| `excluido_em` | `timestamptz` | Sim | `INDEX ix_usuarios_excluido_em` | Soft delete (UTC) |

---

### 2.2 Tabela `eventos`
Eventos acadêmicos criados por Professores ou Administradores.

| Coluna | Tipo PostgreSQL | Nulo | Restrições / Índices / Default | Descrição |
|---|---|---|---|---|
| `id` | `uuid` | Não | `PK` | Identificador do evento |
| `organizador_id` | `uuid` | Não | `FK -> usuarios(id)` (`DeleteBehavior.Restrict`), `INDEX ix_eventos_organizador` | Docente/Admin criador do evento |
| `titulo` | `varchar(200)` | Não | `CHECK (length(trim(titulo)) >= 3)` | Título do evento |
| `descricao` | `text` | Não | - | Descrição e objetivos |
| `categoria` | `varchar(60)` | Não | `INDEX ix_eventos_categoria` | Ex.: Congresso, Minicurso, Palestra, Workshop, Extensão |
| `modalidade` | `varchar(20)` | Não | `CHECK (modalidade IN ('Presencial','Online','Híbrido'))` | Modalidade de realização |
| `data_inicio` | `timestamptz` | Não | `INDEX ix_eventos_data_inicio` | Início do evento em UTC |
| `data_fim` | `timestamptz` | Não | `CHECK (data_fim >= data_inicio)` | Término do evento em UTC |
| `rotulo_dia_mes` | `varchar(12)` | Sim | - | Rótulo curto exibido no card (ex.: `"20 OUT"`) |
| `carga_horaria` | `varchar(40)` | Não | - | Texto exibido na UI/certificado (ex.: `"20 horas"`) |
| `carga_horaria_horas` | `integer` | Não | `CHECK (carga_horaria_horas > 0)` | Valor inteiro em horas para relatórios e validações |
| `local` | `varchar(200)` | Não | - | Auditório, bloco ou link/sala virtual |
| `total_vagas` | `integer` | Não | `CHECK (total_vagas > 0)` | Capacidade máxima |
| `vagas_ocupadas` | `integer` | Não | `DEFAULT 0 CHECK (vagas_ocupadas >= 0 AND vagas_ocupadas <= total_vagas)` | Contador atômico de inscritos ativos |
| `status` | `varchar(20)` | Não | `DEFAULT 'Aberto' CHECK (status IN ('Aberto','Esgotado','Encerrado','Cancelado'))` | Situação do evento |
| `motivo_cancelamento` | `varchar(500)` | Sim | - | Justificativa opcional quando cancelado |
| `imagem_url` | `varchar(500)` | Sim | - | URL opcional do cartaz |
| `xmin` | `xid` (sistema) | Não | `IsRowVersion()` (PostgreSQL `xmin`) | Controle de concorrência otimista em vagas/edição |
| `criado_em` | `timestamptz` | Não | `DEFAULT now()` | Criação (UTC) |
| `atualizado_em` | `timestamptz` | Não | `DEFAULT now()` | Atualização (UTC) |
| `excluido_em` | `timestamptz` | Sim | `INDEX ix_eventos_excluido_em` | Soft delete (UTC) |

---

### 2.3 Tabela `atividades_evento`
Programação detalhada exibida no painel de detalhes do evento (`EventDetailPanel`).

| Coluna | Tipo PostgreSQL | Nulo | Restrições / Índices / Default | Descrição |
|---|---|---|---|---|
| `id` | `uuid` | Não | `PK` | Identificador da atividade |
| `evento_id` | `uuid` | Não | `FK -> eventos(id)` (`DeleteBehavior.Cascade`), `INDEX` | Evento pai |
| `titulo` | `varchar(200)` | Não | - | Título da palestra/oficina |
| `horario` | `varchar(60)` | Não | - | Faixa horária (ex.: `"08:30 - 10:00"`) |
| `palestrante` | `varchar(150)` | Sim | - | Nome do ministrante |
| `local` | `varchar(150)` | Sim | - | Sala/auditório específico |
| `ordem` | `integer` | Não | `DEFAULT 1` | Ordenação na programação |

---

### 2.4 Tabela `inscricoes`
Unifica a inscrição do participante no evento e o respectivo registro de frequência (`status_presenca`).

> **Decisão de Modelagem**: No protótipo Express havia dois mapas separados (`registrations` e `attendances`). No PostgreSQL relacional, cada inscrição ativa corresponde a exatamente um registro de frequência no evento. Unificar `status_presenca` e `checkin_em` dentro de `inscricoes` elimina anomalias de sincronização (presença órfã sem inscrição), mantendo o mesmo `id` (`inscricao.id`) para `RegistrationDto.id` e `ParticipantAttendanceDto.id`.

| Coluna | Tipo PostgreSQL | Nulo | Restrições / Índices / Default | Descrição |
|---|---|---|---|---|
| `id` | `uuid` | Não | `PK` | Identificador da inscrição e frequência |
| `usuario_id` | `uuid` | Não | `FK -> usuarios(id)` (`DeleteBehavior.Restrict`), `INDEX` | Participante inscrito |
| `evento_id` | `uuid` | Não | `FK -> eventos(id)` (`DeleteBehavior.Restrict`), `INDEX` | Evento escolhido |
| `status` | `varchar(20)` | Não | `DEFAULT 'confirmado' CHECK (status IN ('confirmado','pendente','cancelado'))` | Situação da inscrição |
| `codigo_ticket` | `varchar(40)` | Não | `UNIQUE INDEX ux_inscricoes_ticket` | Código CSPRNG do ticket (ex.: `"IFCE-2026-A9C4E1"`) |
| `status_presenca` | `varchar(20)` | Não | `DEFAULT 'pendente' CHECK (status_presenca IN ('pendente','presente','ausente'))` | Controle de presença |
| `checkin_em` | `timestamptz` | Sim | - | Momento do check-in via QR Code ou manual (UTC) |
| `xmin` | `xid` (sistema) | Não | `IsRowVersion()` | Concorrência otimista em cancelamento/presença |
| `criado_em` | `timestamptz` | Não | `DEFAULT now()` | Data da inscrição (UTC) |
| `atualizado_em` | `timestamptz` | Não | `DEFAULT now()` | Atualização (UTC) |

- **Índice único parcial anti-duplicidade**:
  `CREATE UNIQUE INDEX ux_inscricoes_usuario_evento_ativa ON inscricoes (usuario_id, evento_id) WHERE status <> 'cancelado';`
  *(Permite nova inscrição caso o usuário tenha cancelado anteriormente, mas impede duas inscrições ativas simultâneas no mesmo evento.)*

---

### 2.5 Tabela `qrcodes_evento`
Tokens dinâmicos gerados pelo docente para projeção e check-in presencial.

| Coluna | Tipo PostgreSQL | Nulo | Restrições / Índices / Default | Descrição |
|---|---|---|---|---|
| `id` | `uuid` | Não | `PK` | Identificador do QR Code |
| `evento_id` | `uuid` | Não | `FK -> eventos(id)` (`DeleteBehavior.Cascade`), `INDEX` | Evento vinculado |
| `criado_por_id` | `uuid` | Não | `FK -> usuarios(id)` (`DeleteBehavior.Restrict`) | Docente/Admin que gerou o QR |
| `token` | `varchar(128)` | Não | `UNIQUE INDEX ux_qrcodes_token` | Token CSPRNG URL-safe (256 bits) projetado na tela |
| `ativo` | `boolean` | Não | `DEFAULT true` | Indica se é o QR vigente |
| `expira_em` | `timestamptz` | Não | - | Validade em UTC (padrão 24h) |
| `criado_em` | `timestamptz` | Não | `DEFAULT now()` | Momento da geração (UTC) |

- **Índice único parcial**: `CREATE UNIQUE INDEX ux_qrcodes_evento_ativo ON qrcodes_evento (evento_id) WHERE ativo = true;` (garante no máximo 1 QR Code ativo por evento).

---

### 2.6 Tabela `certificados`
Certificados emitidos exclusivamente para participantes com `status_presenca = 'presente'`.

| Coluna | Tipo PostgreSQL | Nulo | Restrições / Índices / Default | Descrição |
|---|---|---|---|---|
| `id` | `uuid` | Não | `PK` | Identificador do certificado |
| `usuario_id` | `uuid` | Não | `FK -> usuarios(id)` (`DeleteBehavior.Restrict`), `INDEX` | Participante certificado |
| `evento_id` | `uuid` | Não | `FK -> eventos(id)` (`DeleteBehavior.Restrict`), `INDEX` | Evento concluído |
| `inscricao_id` | `uuid` | Não | `FK -> inscricoes(id)` (`DeleteBehavior.Restrict`), `UNIQUE INDEX ux_certificados_inscricao` | Garante 1 certificado por inscrição (reemissão atualiza o código e status) |
| `emitido_por_id` | `uuid` | Não | `FK -> usuarios(id)` (`DeleteBehavior.Restrict`) | Docente/Admin emissor |
| `codigo_validacao` | `varchar(64)` | Não | `UNIQUE INDEX ux_certificados_codigo` | Código CSPRNG não sequencial (ex.: `IFCE-CED-2026-CERT-9F3B1C8A`) |
| `carga_horaria` | `varchar(40)` | Não | - | Snapshot da carga horária na emissão |
| `status` | `varchar(20)` | Não | `DEFAULT 'Valido' CHECK (status IN ('Valido','Revogado'))` | Situação para validação pública |
| `motivo_revogacao` | `varchar(500)` | Sim | - | Motivo quando revogado por Admin |
| `emitido_em` | `timestamptz` | Não | `DEFAULT now()` | Data de emissão/reemissão (UTC) |
| `revogado_em` | `timestamptz` | Sim | - | Data de revogação (UTC) |
| `atualizado_em` | `timestamptz` | Não | `DEFAULT now()` | Última alteração (UTC) |

---

### 2.7 Tabela `refresh_tokens`
Sessões persistentes com rotação e detecção de reuso (token armazenado apenas em hash).

| Coluna | Tipo PostgreSQL | Nulo | Restrições / Índices / Default | Descrição |
|---|---|---|---|---|
| `id` | `uuid` | Não | `PK` | Identificador do registro |
| `usuario_id` | `uuid` | Não | `FK -> usuarios(id)` (`DeleteBehavior.Cascade`), `INDEX` | Dono da sessão |
| `familia_id` | `uuid` | Não | `INDEX ix_refresh_tokens_familia` | Identifica a cadeia de rotação para revogação em massa em caso de reuso |
| `token_hash` | `varchar(128)` | Não | `UNIQUE INDEX ux_refresh_tokens_hash` | SHA-256 hex do token opaco |
| `substituido_por_hash` | `varchar(128)` | Sim | - | Hash do token sucessor após rotação |
| `ip_criacao` | `varchar(64)` | Sim | - | IP de origem |
| `user_agent` | `varchar(300)` | Sim | - | User-Agent resumido |
| `expira_em` | `timestamptz` | Não | `INDEX ix_refresh_tokens_expira` | Expiração (ex.: +7 dias) |
| `revogado_em` | `timestamptz` | Sim | - | Se preenchido, token já foi revogado ou rotacionado |
| `criado_em` | `timestamptz` | Não | `DEFAULT now()` | Emissão (UTC) |

---

### 2.8 Tabela `tokens_email`
Tokens de uso único para confirmação de e-mail e recuperação de senha (armazenados apenas em hash SHA-256).

| Coluna | Tipo PostgreSQL | Nulo | Restrições / Índices / Default | Descrição |
|---|---|---|---|---|
| `id` | `uuid` | Não | `PK` | Identificador |
| `usuario_id` | `uuid` | Não | `FK -> usuarios(id)` (`DeleteBehavior.Cascade`), `INDEX` | Usuário alvo |
| `tipo` | `varchar(30)` | Não | `CHECK (tipo IN ('ConfirmacaoEmail','RedefinicaoSenha'))` | Finalidade do token |
| `token_hash` | `varchar(128)` | Não | `UNIQUE INDEX ux_tokens_email_hash` | SHA-256 hex do token opaco |
| `expira_em` | `timestamptz` | Não | - | Expiração curta (24h confirmação / 30min reset) |
| `usado_em` | `timestamptz` | Sim | - | Garante uso único |
| `criado_em` | `timestamptz` | Não | `DEFAULT now()` | Criação (UTC) |

---

### 2.9 Tabela `audit_logs`
Trilha de auditoria imutável (somente inserção e leitura por Administradores).

| Coluna | Tipo PostgreSQL | Nulo | Restrições / Índices / Default | Descrição |
|---|---|---|---|---|
| `id` | `uuid` | Não | `PK` | Identificador |
| `ator_id` | `uuid` | Sim | `FK -> usuarios(id)` (`DeleteBehavior.SetNull`), `INDEX` | Usuário que executou a ação |
| `ator_nome` | `varchar(150)` | Não | - | Snapshot do nome do ator |
| `ator_email` | `varchar(254)` | Não | - | Snapshot do e-mail do ator |
| `acao` | `varchar(80)` | Não | `INDEX ix_audit_logs_acao` | Ex.: `ALTERAR_PAPEL`, `REVOGAR_CERTIFICADO`, `CANCELAR_EVENTO` |
| `tipo_alvo` | `varchar(60)` | Não | - | Ex.: `Usuario`, `Evento`, `Certificado`, `Sistema` |
| `alvo_id` | `varchar(64)` | Sim | - | ID do recurso afetado |
| `rotulo_alvo` | `varchar(255)` | Não | - | Descrição legível para painel administrativo |
| `detalhes_json` | `jsonb` | Sim | - | Metadados estruturados da operação |
| `ip_origem` | `varchar(64)` | Sim | - | IP do cliente |
| `correlation_id` | `varchar(64)` | Sim | - | CorrelationId da requisição HTTP |
| `criado_em` | `timestamptz` | Não | `DEFAULT now()`, `INDEX ix_audit_logs_criado_em DESC` | Timestamp UTC |

---

## 3. Decisões de Integridade e Banco de Dados

1. **DeleteBehavior explícito**:
   - `Restrict` em `eventos.organizador_id`, `inscricoes.usuario_id`, `inscricoes.evento_id`, `certificados.*` e `qrcodes_evento.criado_por_id` para impedir perda acidental de histórico acadêmico/auditoria.
   - `Cascade` apenas em agregados dependentes puros (`atividades_evento`, `refresh_tokens`, `tokens_email`, `qrcodes_evento` ligado ao evento).
   - `SetNull` em `audit_logs.ator_id` preservando os snapshots `ator_nome` e `ator_email`.
2. **Soft Delete com Query Filter Global**:
   - Aplicado em `usuarios` e `eventos` (`excluido_em IS NULL`), com índices únicos parciais permitindo re-cadastro caso uma conta/evento tenha sido logicamente excluído no passado.
3. **Concorrência Otimista (`xmin`)**:
   - Mapeado como `IsRowVersion()` no EF Core + Npgsql em `eventos` (protegendo `vagas_ocupadas <= total_vagas`) e `inscricoes`.
4. **Timezone**:
   - Todas as datas armazenadas em `timestamptz` (UTC) e convertidas para exibição pt-BR apenas na camada de apresentação ou DTOs formatados esperados pelo front (`dd/MM/yyyy` em `RegistrationDto.date`, `CertificateItemDto.issueDate` e `TicketDetailsDto.date`).

-- Script idempotente para PostgreSQL 14+ (SGE-IFCE / Sge-backbone)
-- Compativel com EF Core 6 InitialCreate

BEGIN;

CREATE TABLE IF NOT EXISTS usuarios (
    id uuid NOT NULL,
    nome character varying(150) NOT NULL,
    email character varying(254) NOT NULL,
    senha_hash character varying(255) NOT NULL,
    papel character varying(20) NOT NULL,
    matricula character varying(40) NULL,
    siape character varying(40) NULL,
    avatar_url character varying(500) NULL,
    email_confirmado boolean NOT NULL DEFAULT false,
    ativo boolean NOT NULL DEFAULT true,
    tentativas_falhas integer NOT NULL DEFAULT 0,
    bloqueado_ate timestamp with time zone NULL,
    criado_em timestamp with time zone NOT NULL DEFAULT now(),
    atualizado_em timestamp with time zone NOT NULL DEFAULT now(),
    excluido_em timestamp with time zone NULL,
    CONSTRAINT pk_usuarios PRIMARY KEY (id),
    CONSTRAINT ck_usuarios_nome CHECK (length(trim(nome)) >= 3),
    CONSTRAINT ck_usuarios_papel CHECK (papel IN ('Aluno', 'Professor', 'Administrador')),
    CONSTRAINT ck_usuarios_tentativas_falhas CHECK (tentativas_falhas >= 0)
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_usuarios_email
    ON usuarios (email) WHERE excluido_em IS NULL;
CREATE UNIQUE INDEX IF NOT EXISTS ux_usuarios_matricula
    ON usuarios (matricula) WHERE matricula IS NOT NULL AND excluido_em IS NULL;
CREATE UNIQUE INDEX IF NOT EXISTS ux_usuarios_siape
    ON usuarios (siape) WHERE siape IS NOT NULL AND excluido_em IS NULL;
CREATE INDEX IF NOT EXISTS ix_usuarios_excluido_em
    ON usuarios (excluido_em);

CREATE TABLE IF NOT EXISTS eventos (
    id uuid NOT NULL,
    organizador_id uuid NOT NULL,
    titulo character varying(200) NOT NULL,
    descricao text NOT NULL,
    categoria character varying(60) NOT NULL,
    modalidade character varying(20) NOT NULL,
    data_inicio timestamp with time zone NOT NULL,
    data_fim timestamp with time zone NOT NULL,
    rotulo_dia_mes character varying(12) NULL,
    carga_horaria character varying(40) NOT NULL,
    carga_horaria_horas integer NOT NULL,
    local character varying(200) NOT NULL,
    total_vagas integer NOT NULL,
    vagas_ocupadas integer NOT NULL DEFAULT 0,
    status character varying(20) NOT NULL DEFAULT 'Aberto',
    motivo_cancelamento character varying(500) NULL,
    imagem_url character varying(500) NULL,
    criado_em timestamp with time zone NOT NULL DEFAULT now(),
    atualizado_em timestamp with time zone NOT NULL DEFAULT now(),
    excluido_em timestamp with time zone NULL,
    CONSTRAINT pk_eventos PRIMARY KEY (id),
    CONSTRAINT fk_eventos_usuarios_organizador_id FOREIGN KEY (organizador_id) REFERENCES usuarios (id) ON DELETE RESTRICT,
    CONSTRAINT ck_eventos_titulo CHECK (length(trim(titulo)) >= 3),
    CONSTRAINT ck_eventos_modalidade CHECK (modalidade IN ('Presencial', 'Online', 'Híbrido')),
    CONSTRAINT ck_eventos_datas CHECK (data_fim >= data_inicio),
    CONSTRAINT ck_eventos_carga_horas CHECK (carga_horaria_horas > 0),
    CONSTRAINT ck_eventos_total_vagas CHECK (total_vagas > 0),
    CONSTRAINT ck_eventos_vagas_ocupadas CHECK (vagas_ocupadas >= 0 AND vagas_ocupadas <= total_vagas),
    CONSTRAINT ck_eventos_status CHECK (status IN ('Aberto', 'Esgotado', 'Encerrado', 'Cancelado'))
);

CREATE INDEX IF NOT EXISTS ix_eventos_organizador_id ON eventos (organizador_id);
CREATE INDEX IF NOT EXISTS ix_eventos_categoria ON eventos (categoria);
CREATE INDEX IF NOT EXISTS ix_eventos_data_inicio ON eventos (data_inicio);
CREATE INDEX IF NOT EXISTS ix_eventos_excluido_em ON eventos (excluido_em);

CREATE TABLE IF NOT EXISTS atividades_evento (
    id uuid NOT NULL,
    evento_id uuid NOT NULL,
    titulo character varying(200) NOT NULL,
    horario character varying(60) NOT NULL,
    palestrante character varying(150) NULL,
    local character varying(150) NULL,
    ordem integer NOT NULL DEFAULT 1,
    CONSTRAINT pk_atividades_evento PRIMARY KEY (id),
    CONSTRAINT fk_atividades_evento_eventos_evento_id FOREIGN KEY (evento_id) REFERENCES eventos (id) ON DELETE CASCADE
);

CREATE INDEX IF NOT EXISTS ix_atividades_evento_evento_id ON atividades_evento (evento_id);

CREATE TABLE IF NOT EXISTS inscricoes (
    id uuid NOT NULL,
    usuario_id uuid NOT NULL,
    evento_id uuid NOT NULL,
    status character varying(20) NOT NULL DEFAULT 'confirmado',
    codigo_ticket character varying(64) NOT NULL,
    status_presenca character varying(20) NOT NULL DEFAULT 'pendente',
    checkin_em timestamp with time zone NULL,
    criado_em timestamp with time zone NOT NULL DEFAULT now(),
    atualizado_em timestamp with time zone NOT NULL DEFAULT now(),
    CONSTRAINT pk_inscricoes PRIMARY KEY (id),
    CONSTRAINT fk_inscricoes_usuarios_usuario_id FOREIGN KEY (usuario_id) REFERENCES usuarios (id) ON DELETE RESTRICT,
    CONSTRAINT fk_inscricoes_eventos_evento_id FOREIGN KEY (evento_id) REFERENCES eventos (id) ON DELETE RESTRICT,
    CONSTRAINT ck_inscricoes_status CHECK (status IN ('confirmado', 'pendente', 'cancelado')),
    CONSTRAINT ck_inscricoes_presenca CHECK (status_presenca IN ('pendente', 'presente', 'ausente'))
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_inscricoes_ticket ON inscricoes (codigo_ticket);
CREATE INDEX IF NOT EXISTS ix_inscricoes_usuario_id ON inscricoes (usuario_id);
CREATE INDEX IF NOT EXISTS ix_inscricoes_evento_id ON inscricoes (evento_id);
CREATE UNIQUE INDEX IF NOT EXISTS ux_inscricoes_usuario_evento_ativa
    ON inscricoes (usuario_id, evento_id) WHERE status <> 'cancelado';

CREATE TABLE IF NOT EXISTS qrcodes_evento (
    id uuid NOT NULL,
    evento_id uuid NOT NULL,
    criado_por_id uuid NOT NULL,
    token character varying(128) NOT NULL,
    ativo boolean NOT NULL DEFAULT true,
    expira_em timestamp with time zone NOT NULL,
    criado_em timestamp with time zone NOT NULL DEFAULT now(),
    CONSTRAINT pk_qrcodes_evento PRIMARY KEY (id),
    CONSTRAINT fk_qrcodes_evento_eventos_evento_id FOREIGN KEY (evento_id) REFERENCES eventos (id) ON DELETE CASCADE,
    CONSTRAINT fk_qrcodes_evento_usuarios_criado_por_id FOREIGN KEY (criado_por_id) REFERENCES usuarios (id) ON DELETE RESTRICT
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_qrcodes_token ON qrcodes_evento (token);
CREATE UNIQUE INDEX IF NOT EXISTS ux_qrcodes_evento_ativo ON qrcodes_evento (evento_id) WHERE ativo = true;

CREATE TABLE IF NOT EXISTS certificados (
    id uuid NOT NULL,
    usuario_id uuid NOT NULL,
    evento_id uuid NOT NULL,
    inscricao_id uuid NOT NULL,
    emitido_por_id uuid NOT NULL,
    codigo_validacao character varying(64) NOT NULL,
    carga_horaria character varying(40) NOT NULL,
    status character varying(20) NOT NULL DEFAULT 'Valido',
    motivo_revogacao character varying(500) NULL,
    emitido_em timestamp with time zone NOT NULL DEFAULT now(),
    revogado_em timestamp with time zone NULL,
    atualizado_em timestamp with time zone NOT NULL DEFAULT now(),
    CONSTRAINT pk_certificados PRIMARY KEY (id),
    CONSTRAINT fk_certificados_usuarios_usuario_id FOREIGN KEY (usuario_id) REFERENCES usuarios (id) ON DELETE RESTRICT,
    CONSTRAINT fk_certificados_eventos_evento_id FOREIGN KEY (evento_id) REFERENCES eventos (id) ON DELETE RESTRICT,
    CONSTRAINT fk_certificados_inscricoes_inscricao_id FOREIGN KEY (inscricao_id) REFERENCES inscricoes (id) ON DELETE RESTRICT,
    CONSTRAINT fk_certificados_usuarios_emitido_por_id FOREIGN KEY (emitido_por_id) REFERENCES usuarios (id) ON DELETE RESTRICT,
    CONSTRAINT ck_certificados_status CHECK (status IN ('Valido', 'Revogado'))
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_certificados_codigo ON certificados (codigo_validacao);
CREATE UNIQUE INDEX IF NOT EXISTS ux_certificados_inscricao ON certificados (inscricao_id);
CREATE INDEX IF NOT EXISTS ix_certificados_usuario_id ON certificados (usuario_id);
CREATE INDEX IF NOT EXISTS ix_certificados_evento_id ON certificados (evento_id);

CREATE TABLE IF NOT EXISTS refresh_tokens (
    id uuid NOT NULL,
    usuario_id uuid NOT NULL,
    familia_id uuid NOT NULL,
    token_hash character varying(128) NOT NULL,
    substituido_por_hash character varying(128) NULL,
    ip_criacao character varying(64) NULL,
    user_agent character varying(300) NULL,
    expira_em timestamp with time zone NOT NULL,
    revogado_em timestamp with time zone NULL,
    criado_em timestamp with time zone NOT NULL DEFAULT now(),
    CONSTRAINT pk_refresh_tokens PRIMARY KEY (id),
    CONSTRAINT fk_refresh_tokens_usuarios_usuario_id FOREIGN KEY (usuario_id) REFERENCES usuarios (id) ON DELETE CASCADE
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_refresh_tokens_hash ON refresh_tokens (token_hash);
CREATE INDEX IF NOT EXISTS ix_refresh_tokens_familia ON refresh_tokens (familia_id);
CREATE INDEX IF NOT EXISTS ix_refresh_tokens_expira ON refresh_tokens (expira_em);

CREATE TABLE IF NOT EXISTS tokens_email (
    id uuid NOT NULL,
    usuario_id uuid NOT NULL,
    tipo character varying(30) NOT NULL,
    token_hash character varying(128) NOT NULL,
    expira_em timestamp with time zone NOT NULL,
    usado_em timestamp with time zone NULL,
    criado_em timestamp with time zone NOT NULL DEFAULT now(),
    CONSTRAINT pk_tokens_email PRIMARY KEY (id),
    CONSTRAINT fk_tokens_email_usuarios_usuario_id FOREIGN KEY (usuario_id) REFERENCES usuarios (id) ON DELETE CASCADE,
    CONSTRAINT ck_tokens_email_tipo CHECK (tipo IN ('ConfirmacaoEmail', 'RedefinicaoSenha'))
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_tokens_email_hash ON tokens_email (token_hash);
CREATE INDEX IF NOT EXISTS ix_tokens_email_usuario_id ON tokens_email (usuario_id);

CREATE TABLE IF NOT EXISTS audit_logs (
    id uuid NOT NULL,
    ator_id uuid NULL,
    ator_nome character varying(150) NOT NULL,
    ator_email character varying(254) NOT NULL,
    acao character varying(80) NOT NULL,
    tipo_alvo character varying(60) NOT NULL,
    alvo_id character varying(64) NULL,
    rotulo_alvo character varying(255) NOT NULL,
    detalhes_json jsonb NULL,
    ip_origem character varying(64) NULL,
    correlation_id character varying(64) NULL,
    criado_em timestamp with time zone NOT NULL DEFAULT now(),
    CONSTRAINT pk_audit_logs PRIMARY KEY (id),
    CONSTRAINT fk_audit_logs_usuarios_ator_id FOREIGN KEY (ator_id) REFERENCES usuarios (id) ON DELETE SET NULL
);

CREATE INDEX IF NOT EXISTS ix_audit_logs_acao ON audit_logs (acao);
CREATE INDEX IF NOT EXISTS ix_audit_logs_criado_em ON audit_logs (criado_em DESC);

CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL,
    CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId")
);

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261204000000_InitialCreate', '6.0.33')
ON CONFLICT ("MigrationId") DO NOTHING;

COMMIT;

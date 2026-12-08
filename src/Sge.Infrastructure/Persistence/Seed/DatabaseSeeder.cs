using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Sge.Application.Abstractions;
using Sge.Domain.Entities;
using Sge.Domain.Enums;

namespace Sge.Infrastructure.Persistence.Seed;

public sealed class DatabaseSeeder
{
    private readonly SgeDbContext _db;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IDateTimeProvider _clock;
    private readonly IConfiguration _config;
    private readonly ILogger<DatabaseSeeder> _logger;

    public DatabaseSeeder(
        SgeDbContext db,
        IPasswordHasher passwordHasher,
        IDateTimeProvider clock,
        IConfiguration config,
        ILogger<DatabaseSeeder> logger)
    {
        _db = db;
        _passwordHasher = passwordHasher;
        _clock = clock;
        _config = config;
        _logger = logger;
    }

    public async Task SeedAsync(bool isDevelopment, CancellationToken ct = default)
    {
        var now = _clock.UtcNow;

        // 1. Resolve the explicitly configured root administrator. Never create or
        // transfer the root privilege implicitly during application startup.
        var adminEmail = _config["SEED_ADMIN_EMAIL"]?.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(adminEmail))
            throw new InvalidOperationException("SEED_ADMIN_EMAIL deve identificar a conta de administrador raiz esperada.");

        // IgnoreQueryFilters is intentional here so a soft-deleted duplicate is
        // detected as ambiguity and can never be selected as the root account.
        var matchingAccounts = await _db.Usuarios.IgnoreQueryFilters()
            .Where(u => u.Email.Trim().ToLower() == adminEmail)
            .ToListAsync(ct);

        if (matchingAccounts.Count != 1)
        {
            var reason = matchingAccounts.Count == 0
                ? "não corresponde a uma conta existente"
                : "corresponde a mais de uma conta após normalização";
            throw new InvalidOperationException($"SEED_ADMIN_EMAIL {reason}; a inicialização foi interrompida sem alterar o administrador raiz.");
        }

        var configuredAccount = matchingAccounts[0];
        if (!string.Equals(configuredAccount.Email, adminEmail, StringComparison.Ordinal))
            throw new InvalidOperationException("A conta indicada por SEED_ADMIN_EMAIL não possui e-mail canônico em minúsculas; corrija o cadastro por procedimento controlado antes de iniciar a API.");
        if (configuredAccount.Papel != PapelUsuario.Administrador || !configuredAccount.Ativo || configuredAccount.ExcluidoEm is not null)
            throw new InvalidOperationException("SEED_ADMIN_EMAIL deve corresponder a uma única conta ativa, não excluída logicamente e com papel Administrador.");

        var rootAccounts = await _db.Usuarios.IgnoreQueryFilters()
            .Where(u => u.AdministradorRaiz)
            .ToListAsync(ct);

        if (rootAccounts.Count > 1)
            throw new InvalidOperationException("Há mais de uma conta marcada como administrador raiz; a inicialização foi interrompida para intervenção manual.");

        if (rootAccounts.Count == 1)
        {
            var existingRoot = rootAccounts[0];
            if (existingRoot.Papel != PapelUsuario.Administrador || !existingRoot.Ativo || existingRoot.ExcluidoEm is not null)
                throw new InvalidOperationException("A conta marcada como administrador raiz está inativa, excluída ou com papel inconsistente; a inicialização foi interrompida para intervenção manual.");

            if (existingRoot.Id != configuredAccount.Id)
                throw new InvalidOperationException("A conta raiz existente difere da conta indicada por SEED_ADMIN_EMAIL; nenhum privilégio foi transferido. Corrija a configuração ou intervenha manualmente antes de iniciar a API.");
        }
        else
        {
            configuredAccount.AdministradorRaiz = true;
            configuredAccount.AtualizadoEm = now;
            try
            {
                // The filtered unique index is the cross-process guard if two
                // application instances attempt to initialize different roots.
                await _db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex)
            {
                throw new InvalidOperationException("Não foi possível designar a conta raiz. Verifique a restrição única ux_usuarios_admin_raiz e o estado atual do banco antes de reiniciar.", ex);
            }
        }

        // 2. Seed de desenvolvimento (apenas Development + SEED_DEV_ENABLED=true)
        var seedDev = isDevelopment &&
            string.Equals(_config["SEED_DEV_ENABLED"], "true", StringComparison.OrdinalIgnoreCase);

        if (!seedDev) return;

        if (await _db.Eventos.AnyAsync(ct)) return;

        var devPassword = _config["SEED_DEV_PASSWORD"];
        var placeholderHash = string.IsNullOrWhiteSpace(devPassword)
            ? _passwordHasher.Hash(Guid.NewGuid().ToString("N") + "A1!")
            : _passwordHasher.Hash(devPassword);

        var teacher = await _db.Usuarios.FirstOrDefaultAsync(u => u.Email == "carlos.lima@ifce.edu.br", ct);
        if (teacher is null)
        {
            teacher = new Usuario
            {
                Id = Guid.Parse("20000000-0000-4000-8000-000000000001"),
                Nome = "Prof. Dr. Carlos Eduardo Lima",
                Email = "carlos.lima@ifce.edu.br",
                SenhaHash = placeholderHash,
                Papel = PapelUsuario.Professor,
                Siape = "1842910",
                EmailConfirmado = !string.IsNullOrWhiteSpace(devPassword),
                Ativo = true,
                CriadoEm = now,
                AtualizadoEm = now
            };
            _db.Usuarios.Add(teacher);
        }

        var student = await _db.Usuarios.FirstOrDefaultAsync(u => u.Email == "maria.clara@aluno.ifce.edu.br", ct);
        if (student is null)
        {
            student = new Usuario
            {
                Id = Guid.Parse("20000000-0000-4000-8000-000000000002"),
                Nome = "Maria Clara Oliveira",
                Email = "maria.clara@aluno.ifce.edu.br",
                SenhaHash = placeholderHash,
                Papel = PapelUsuario.Aluno,
                Matricula = "202410450012",
                EmailConfirmado = !string.IsNullOrWhiteSpace(devPassword),
                Ativo = true,
                CriadoEm = now,
                AtualizadoEm = now
            };
            _db.Usuarios.Add(student);
        }

        var event1 = new Evento
        {
            Id = Guid.Parse("30000000-0000-4000-8000-000000000001"),
            OrganizadorId = teacher.Id,
            Titulo = "Semana de Tecnologia e Inovação do IFCE Cedro",
            Descricao = "Ciclo de palestras, oficinas práticas e mostra de projetos de pesquisa e extensão.",
            Categoria = "Congresso",
            Modalidade = ModalidadeEvento.Presencial,
            DataInicio = now.AddDays(15),
            DataFim = now.AddDays(17),
            RotuloDiaMes = now.AddDays(15).ToString("dd MMM").ToUpperInvariant().Replace(".", ""),
            CargaHoraria = "20 horas",
            CargaHorariaHoras = 20,
            Local = "Auditório Principal - Campus Cedro",
            TotalVagas = 120,
            VagasOcupadas = 1,
            Status = StatusEvento.Aberto,
            CriadoEm = now,
            AtualizadoEm = now,
            Atividades = new List<AtividadeEvento>
            {
                new()
                {
                    Id = Guid.NewGuid(),
                    Titulo = "Abertura: Inteligência Artificial na Educação Pública",
                    Horario = "08:30 - 10:00",
                    Palestrante = "Prof. Dr. Carlos Eduardo Lima",
                    Local = "Auditório Principal",
                    Ordem = 1
                }
            }
        };

        var event2 = new Evento
        {
            Id = Guid.Parse("30000000-0000-4000-8000-000000000002"),
            OrganizadorId = teacher.Id,
            Titulo = "Minicurso de Automação Industrial e IoT",
            Descricao = "Introdução prática ao monitoramento de sensores industriais com microcontroladores e MQTT.",
            Categoria = "Minicurso",
            Modalidade = ModalidadeEvento.Presencial,
            DataInicio = now.AddDays(22),
            DataFim = now.AddDays(22).AddHours(4),
            RotuloDiaMes = now.AddDays(22).ToString("dd MMM").ToUpperInvariant().Replace(".", ""),
            CargaHoraria = "4 horas",
            CargaHorariaHoras = 4,
            Local = "Laboratório de Automação - Bloco B",
            TotalVagas = 40,
            VagasOcupadas = 0,
            Status = StatusEvento.Aberto,
            CriadoEm = now,
            AtualizadoEm = now
        };

        var inscricao1 = new Inscricao
        {
            Id = Guid.Parse("40000000-0000-4000-8000-000000000001"),
            UsuarioId = student.Id,
            EventoId = event1.Id,
            Status = StatusInscricao.Confirmado,
            CodigoTicket = "IFCE-2026-0001",
            StatusPresenca = StatusPresenca.Presente,
            CheckInEm = now,
            CriadoEm = now,
            AtualizadoEm = now
        };

        var cert1 = new Certificado
        {
            Id = Guid.Parse("50000000-0000-4000-8000-000000000001"),
            UsuarioId = student.Id,
            EventoId = event1.Id,
            InscricaoId = inscricao1.Id,
            EmitidoPorId = teacher.Id,
            CodigoValidacao = "IFCE-CED-2026-CERT-8F4A92",
            CargaHoraria = event1.CargaHoraria,
            Status = StatusCertificado.Valido,
            EmitidoEm = now,
            AtualizadoEm = now
        };

        _db.Eventos.AddRange(event1, event2);
        _db.Inscricoes.Add(inscricao1);
        _db.Certificados.Add(cert1);

        await _db.SaveChangesAsync(ct);
        _logger.LogInformation("Seed de desenvolvimento aplicado.");
    }
}

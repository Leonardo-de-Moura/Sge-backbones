namespace Sge.Domain.Enums;

public enum PapelUsuario
{
    Aluno = 1,
    Professor = 2,
    Administrador = 3
}

public enum ModalidadeEvento
{
    Presencial = 1,
    Online = 2,
    Hibrido = 3
}

public enum StatusEvento
{
    Aberto = 1,
    Esgotado = 2,
    Encerrado = 3,
    Cancelado = 4
}

public enum StatusInscricao
{
    Confirmado = 1,
    Pendente = 2,
    Cancelado = 3
}

public enum StatusPresenca
{
    // With CheckInEm populated, Pendente is a captured QR check-in awaiting teacher review.
    // Presente is the teacher-approved state; Ausente is rejected/marked absent.
    Pendente = 1,
    Presente = 2,
    Ausente = 3
}

public enum StatusCertificado
{
    Valido = 1,
    Revogado = 2
}

public enum TipoTokenEmail
{
    ConfirmacaoEmail = 1,
    RedefinicaoSenha = 2
}

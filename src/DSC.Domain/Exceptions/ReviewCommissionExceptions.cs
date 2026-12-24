namespace DSC.Domain.Exceptions;

public sealed class ReviewCommissionInviteeNotEligibleException()
    : DomainException(
        "Solo se puede invitar a dirigentes con IM III y el nivel Asesor Personal de Formación."
    );

public sealed class AlreadyInReviewCommissionException()
    : InvalidOperationException(
        "El dirigente ya es miembro de la Comisión Revisora o tiene una invitación pendiente."
    );

public sealed class ReviewCommissionInvitationAlreadyAnsweredException()
    : InvalidOperationException("Esta invitación ya fue respondida.");

public sealed class ReviewCommissionInvitationExpiredException()
    : InvalidOperationException("La invitación venció.");

public sealed class ReviewCommissionInvitationCancelledException()
    : InvalidOperationException(
        "La invitación quedó cancelada: al aceptarla ya no tenías vigentes IM III y el nivel Asesor Personal de Formación."
    );

public sealed class NotAReviewCommissionMemberException()
    : InvalidOperationException("El dirigente no es miembro de la Comisión Revisora.");

public sealed class ReviewCommissionMemberNotFoundException()
    : KeyNotFoundException("El miembro de la Comisión Revisora no existe.");

public sealed class ReviewCommissionInvitationNotFoundException()
    : KeyNotFoundException("La invitación de la Comisión Revisora no existe.");

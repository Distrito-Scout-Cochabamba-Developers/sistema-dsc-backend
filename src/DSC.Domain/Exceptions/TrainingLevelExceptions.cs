namespace DSC.Domain.Exceptions;

public sealed class InvalidTrainingLevelGrantDateException()
    : DomainException("La fecha de obtención del nivel no puede ser futura.");

public sealed class TrainingLevelNotFoundException()
    : DomainException("El nivel de formación no existe o está inactivo.");

public sealed class InvalidTrainingLevelCertificateException()
    : DomainException(
        "El certificado no existe, no es un certificado de nivel de formación o lo subió otra persona."
    );

public sealed class TrainingLevelCertificateAlreadyUsedException()
    : InvalidOperationException("El certificado ya respalda otro nivel de formación.");

public sealed class TrainingLevelAlreadyGrantedException()
    : InvalidOperationException("El dirigente ya tiene este nivel de formación vigente.");

public sealed class TrainingLevelWithdrawalReasonRequiredException()
    : DomainException("El retiro de un nivel de formación requiere un motivo.");

public sealed class TrainingLevelWithdrawalReasonTooLongException(int maxLength)
    : DomainException($"El motivo del retiro admite hasta {maxLength} caracteres.");

public sealed class TrainingLevelGrantNotFoundException()
    : KeyNotFoundException("El dirigente no tiene registrado ese nivel de formación.");

public sealed class TrainingLevelAlreadyWithdrawnException()
    : InvalidOperationException("Este nivel de formación ya fue retirado.");

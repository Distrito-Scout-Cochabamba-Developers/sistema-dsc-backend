namespace DSC.Domain.Exceptions;

public sealed class InvalidTrainingLevelGrantDateException()
    : DomainException("La fecha de obtención del nivel no puede ser futura.");

public sealed class TrainingLevelAlreadyGrantedException()
    : InvalidOperationException("El dirigente ya tiene este nivel de formación vigente.");

public sealed class TrainingLevelWithdrawalReasonRequiredException()
    : DomainException("El retiro de un nivel de formación requiere un motivo.");

public sealed class TrainingLevelAlreadyWithdrawnException()
    : InvalidOperationException("Este nivel de formación ya fue retirado.");

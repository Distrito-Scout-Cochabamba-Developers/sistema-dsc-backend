namespace DSC.Domain.Exceptions;

public sealed class CapacityPermissionException : Exception
{
    public CapacityPermissionException()
        : base(
            "Solo ADMIN o CAE pueden ampliar el cupo o establecerlo sin límite cuando la sede tiene tope."
        ) { }
}

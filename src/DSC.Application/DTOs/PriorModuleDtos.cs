using DSC.Domain.Entities;

namespace DSC.Application.DTOs;

public record class PersonRefDto(long PersonId, string FullName)
{
    public static PersonRefDto From(Person person) => new(person.Id, person.FullName);
}

public record class RegisterPriorModuleDto(
    long? ModuleId,
    DateOnly? ApprovalDate,
    long? CertificateFileId,
    string? Notes
);

public record class PriorModuleRecordDto(
    long Id,
    long PersonId,
    long ModuleId,
    DateOnly ApprovalDate,
    string Origin,
    PersonRefDto RegisteredBy,
    DateTime RegisteredAt,
    long CertificateFileId
);

namespace DSC.Domain.ValueObjects;

/// <summary>Datos obligatorios del perfil de un dirigente dado de alta por Secretaría.</summary>
public sealed record LeaderProfile(string FirstName, string LastName, string Phone, string Email);

using DSC.Domain.Entities;
using DSC.Domain.Enums;
using DSC.Domain.Exceptions;

namespace DSC.UnitTests.Domain;

public class ScoutLeaderTrainingLevelTests
{
    private const long PersonId = 42;
    private const long GrantorUserId = 7;
    private static readonly DateOnly Today = new(2026, 12, 5);
    private static readonly DateTime Now = new(2026, 12, 5, 14, 20, 0, DateTimeKind.Utc);

    private static ScoutLeaderTrainingLevel Grant(
        short levelId = 1,
        DateOnly? grantedOn = null,
        long? certificateFileId = null,
        params ScoutLeaderTrainingLevel[] personLevels
    ) =>
        ScoutLeaderTrainingLevel.Grant(
            PersonId,
            levelId,
            TrainingLevelOrigin.ManualRegistration,
            grantedOn ?? new DateOnly(2025, 8, 10),
            GrantorUserId,
            Now,
            certificateFileId,
            "Curso 2025",
            Today,
            personLevels
        );

    [Fact]
    public void GrantedLevelKeepsOriginGrantorDateAndCertificate()
    {
        var level = Grant(certificateFileId: 288);

        Assert.True(level.IsCurrent);
        Assert.Equal(PersonId, level.PersonId);
        Assert.Equal((short)1, level.TrainingLevelId.Value);
        Assert.Equal(TrainingLevelOrigin.ManualRegistration, level.Origin);
        Assert.Equal(new DateOnly(2025, 8, 10), level.GrantedOn);
        Assert.Equal(GrantorUserId, level.GrantedByUserId);
        Assert.Equal(Now, level.GrantedAt);
        Assert.Equal(288, level.CertificateFileId);
        Assert.Equal("Curso 2025", level.Notes);
    }

    [Fact]
    public void CertificateIsOptional()
    {
        Assert.Null(Grant().CertificateFileId);
    }

    [Fact]
    public void GrantDateCannotBeInTheFuture()
    {
        Assert.Throws<InvalidTrainingLevelGrantDateException>(() =>
            Grant(grantedOn: Today.AddDays(1))
        );
    }

    [Fact]
    public void GrantDateCanBeToday()
    {
        Assert.Equal(Today, Grant(grantedOn: Today).GrantedOn);
    }

    [Fact]
    public void SameLevelCannotBeCurrentTwice()
    {
        var existing = Grant();

        Assert.Throws<TrainingLevelAlreadyGrantedException>(() => Grant(personLevels: existing));
    }

    [Fact]
    public void AnotherLevelCanBeGranted()
    {
        var existing = Grant(levelId: 1);

        Assert.Equal((short)2, Grant(levelId: 2, personLevels: existing).TrainingLevelId.Value);
    }

    [Fact]
    public void WithdrawnLevelCanBeGrantedAgain()
    {
        var withdrawn = Grant();
        withdrawn.Withdraw("Otorgado por error", 9, Now);

        Assert.True(Grant(personLevels: withdrawn).IsCurrent);
    }

    [Fact]
    public void WithdrawalRecordsReasonWhoAndWhen()
    {
        var level = Grant();

        level.Withdraw("  Otorgado por error  ", 9, Now);

        Assert.False(level.IsCurrent);
        Assert.Equal("Otorgado por error", level.WithdrawalReason);
        Assert.Equal(9, level.WithdrawnByUserId);
        Assert.Equal(Now, level.WithdrawnAt);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void WithdrawalRequiresAReason(string reason)
    {
        var level = Grant();

        Assert.Throws<TrainingLevelWithdrawalReasonRequiredException>(() =>
            level.Withdraw(reason, 9, Now)
        );
        Assert.True(level.IsCurrent);
    }

    [Fact]
    public void LevelCannotBeWithdrawnTwice()
    {
        var level = Grant();
        level.Withdraw("Otorgado por error", 9, Now);

        Assert.Throws<TrainingLevelAlreadyWithdrawnException>(() =>
            level.Withdraw("Otra vez", 10, Now.AddHours(1))
        );
        Assert.Equal(9, level.WithdrawnByUserId);
    }
}

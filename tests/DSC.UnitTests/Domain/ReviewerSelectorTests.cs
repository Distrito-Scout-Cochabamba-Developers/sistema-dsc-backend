using DSC.Domain.Entities;
using DSC.Domain.Services;

namespace DSC.UnitTests.Domain;

public class ReviewerSelectorTests
{
    private const long A = 10;
    private const long B = 11;
    private const long C = 12;
    private const long LeaderGroup = 100;
    private const long OtherGroup = 200;

    private static readonly ReviewerPreferences Preferences = new(LeaderGroup, BranchCodes.Cubs);

    [Fact]
    public void AnotherGroupWithTheBranchWinsDespiteItsLoad()
    {
        Assert.Equal(A, Select(Preferences, StoryCandidates()));
    }

    [Fact]
    public void AnotherGroupIsPreferredOverBranchAndLoad()
    {
        Assert.Equal(
            A,
            Select(
                Preferences,
                [
                    Candidate(B, LeaderGroup, [BranchCodes.Cubs], 0),
                    Candidate(A, OtherGroup, [BranchCodes.Rovers], 9),
                ]
            )
        );
    }

    [Fact]
    public void TheBranchIsPreferredOverLoad()
    {
        Assert.Equal(
            A,
            Select(
                Preferences,
                [
                    Candidate(B, OtherGroup, [BranchCodes.Rovers], 0),
                    Candidate(A, OtherGroup, [BranchCodes.Rovers, BranchCodes.Cubs], 9),
                ]
            )
        );
    }

    [Fact]
    public void WithEqualGroupAndBranchTheLowestLoadWins()
    {
        Assert.Equal(
            A,
            Select(
                Preferences,
                [
                    Candidate(B, OtherGroup, [BranchCodes.Cubs], 4),
                    Candidate(A, OtherGroup, [BranchCodes.Cubs], 1),
                ]
            )
        );
    }

    [Fact]
    public void FullTiesAreBrokenAtRandomAmongTheBestOnly()
    {
        ReviewerCandidate[] candidates =
        [
            Candidate(A, OtherGroup, [BranchCodes.Cubs], 1),
            Candidate(B, OtherGroup, [BranchCodes.Cubs], 1),
            Candidate(C, OtherGroup, [BranchCodes.Cubs], 2),
        ];

        var chosen = Enumerable
            .Range(0, 100)
            .Select(seed => Select(Preferences, candidates, seed))
            .ToHashSet();

        Assert.Equal([A, B], chosen.Order());
    }

    [Fact]
    public void TheSameSeedGivesTheSameReviewerInAnyInputOrder()
    {
        var candidates = Enumerable
            .Range(10, 20)
            .Select(id => Candidate(id, OtherGroup, [BranchCodes.Cubs], 0))
            .ToArray();

        Assert.All(
            Enumerable.Range(0, 20),
            seed =>
                Assert.Equal(
                    Select(Preferences, candidates, seed),
                    Select(Preferences, candidates.Reverse().ToArray(), seed)
                )
        );
    }

    [Fact]
    public void WithoutCandidatesThereIsNoReviewer()
    {
        Assert.Null(Select(Preferences, []));
    }

    [Fact]
    public void AnUnknownGroupIsNotTheSameGroup()
    {
        Assert.Equal(
            A,
            Select(
                Preferences with
                {
                    LeaderScoutGroupId = null,
                },
                [Candidate(B, LeaderGroup, [], 0), Candidate(A, null, [BranchCodes.Cubs], 5)]
            )
        );
    }

    private static ReviewerCandidate[] StoryCandidates() =>
        [
            Candidate(C, LeaderGroup, [BranchCodes.Cubs], 0),
            Candidate(B, OtherGroup, [BranchCodes.Rovers], 0),
            Candidate(A, OtherGroup, [BranchCodes.Cubs], 3),
        ];

    private static ReviewerCandidate Candidate(
        long personId,
        long? groupId,
        string[] branches,
        int activeReviews
    ) => new(personId, groupId, branches, activeReviews);

    private static long? Select(
        ReviewerPreferences preferences,
        IReadOnlyCollection<ReviewerCandidate> candidates,
        int seed = 1
    ) => ReviewerSelector.Select(preferences, candidates, new Random(seed))?.PersonId;
}

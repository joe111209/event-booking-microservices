using System.ComponentModel.DataAnnotations;

namespace Shared.Config;

public sealed class AssignmentOptions
{
    public const string SectionName = "Assignment";

    [Range(1, int.MaxValue, ErrorMessage = "Assignment:Number (N) must be set via config or ASSIGNMENT_NUMBER env var.")]
    public int Number { get; set; }

    public string ProjectName { get; set; } = "Events";

    [Range(1, 3)]
    public int MaxSeatsPerBooking { get; set; } = 3;

    public int[] CapacityOffsets { get; set; } = [20, 25, 30];

    public string NamespaceName => $"scm-{Number}";

    public IReadOnlyList<ResourceSeed> GetInitialResources() =>
    [
        new($"{Number}-R1", Number + CapacityOffsets[0]),
        new($"{Number}-R2", Number + CapacityOffsets[1]),
        new($"{Number}-R3", Number + CapacityOffsets[2])
    ];
}

public sealed record ResourceSeed(string ResourceId, int InitialCapacity);

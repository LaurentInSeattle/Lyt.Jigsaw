namespace Lyt.Jigsaw.Model;


[JsonSourceGenerationOptions(
    WriteIndented = true,
    AllowTrailingCommas = true,
    IgnoreReadOnlyProperties = true,
    IgnoreReadOnlyFields = true,
    ReferenceHandler = JsonKnownReferenceHandler.IgnoreCycles
    )]

[JsonSerializable(typeof(JigsawModel))]
[JsonSerializable(typeof(Game))]
[JsonSerializable(typeof(GameStatistics))]
[JsonSerializable(typeof(Puzzle))]
[JsonSerializable(typeof(PuzzleParameters))]
[JsonSerializable(typeof(Group))]
[JsonSerializable(typeof(Piece))]
[JsonSerializable(typeof(IntPointList))]
[JsonSerializable(typeof(Location))]
[JsonSerializable(typeof(IntPosition))]

public partial class AppJsonContext : JsonSerializerContext { }
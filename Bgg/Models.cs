namespace AgenticAIBGGBrowser.Bgg;

public record BggSearchResult(int Id, string Name, int? Year);

public record BggGame(
    int Id,
    string Name,
    int? Year,
    string Description,
    int MinPlayers,
    int MaxPlayers,
    int MinPlaytime,
    int MaxPlaytime,
    double AverageRating,
    double BayesAverage,
    int? BoardGameRank,
    double AverageWeight,
    List<string> Mechanics,
    List<string> Categories,
    List<string> Designers
);

public record BggCollectionItem(
    int Id,
    string Name,
    int? Year,
    int MinPlayers,
    int MaxPlayers,
    int MinPlaytime,
    int MaxPlaytime,
    double UserRating,
    double AverageRating,
    int NumPlays,
    bool Owned
);

public record BggPlay(
    int Id,
    string GameName,
    int GameId,
    string Date,
    int Quantity,
    int Length
);

public record BggHotItem(int Rank, int Id, string Name, int? Year);

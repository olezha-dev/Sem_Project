namespace Project.ORM;

internal sealed record Card(int Id, string Title, string ImageUrl, string Description = "", string Suit = "");

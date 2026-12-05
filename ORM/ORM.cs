using System;
using Npgsql;

namespace Project.ORM;

internal sealed class ORM : IAsyncDisposable
{
    private readonly NpgsqlDataSource _dataSource;

    public ORM(string connectionString)
    {
        _dataSource = NpgsqlDataSource.Create(connectionString);
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await using var command = _dataSource.CreateCommand("""
            CREATE TABLE IF NOT EXISTS cards (
                id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
                title text NOT NULL,
                image_url text NOT NULL
            );
            ALTER TABLE cards ADD COLUMN IF NOT EXISTS description text NOT NULL DEFAULT '';
            ALTER TABLE cards ADD COLUMN IF NOT EXISTS suit text NOT NULL DEFAULT '';
            """);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<Card?> GetCardByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var command = _dataSource.CreateCommand(
            "SELECT id, title, image_url, description, suit FROM cards WHERE id = @id");
        command.Parameters.AddWithValue("id", id);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadCard(reader) : null;
    }
    public async Task<Card> InsertCardAsync(
        string title, string imageUrl, CancellationToken cancellationToken = default) =>
        await InsertCardAsync(title, imageUrl, "", "", cancellationToken);

    public async Task<IReadOnlyList<(int Id, string Title)>> GetCardSummariesAsync()
    {
        await using var command = _dataSource.CreateCommand("SELECT id, title FROM cards ORDER BY id DESC");
        await using var reader = await command.ExecuteReaderAsync();
        var summaries = new List<(int Id, string Title)>();
        while (await reader.ReadAsync())
        {
            summaries.Add((reader.GetInt32(0), reader.GetString(1)));
        }

        return summaries;
    }

    public async Task<Card> InsertCardAsync(
        string title, string imageUrl, string description, string suit,
        CancellationToken cancellationToken = default)
    {
        await using var command = _dataSource.CreateCommand("""
            INSERT INTO cards (title, image_url, description, suit)
            VALUES (@title, @image_url, @description, @suit)
            RETURNING id
            """);
        command.Parameters.AddWithValue("title", title);
        command.Parameters.AddWithValue("image_url", imageUrl);
        command.Parameters.AddWithValue("description", description);
        command.Parameters.AddWithValue("suit", suit);
        var id = (int)(await command.ExecuteScalarAsync(cancellationToken)
            ?? throw new InvalidOperationException("The inserted card did not return an ID."));
        return new Card(id, title, imageUrl, description, suit);
    }

    public async Task<bool> UpdateCardAsync(Card card, CancellationToken cancellationToken = default)
    {
        await using var command = _dataSource.CreateCommand(
            "UPDATE cards SET title = @title, image_url = @image_url, description = @description, suit = @suit WHERE id = @id");
        command.Parameters.AddWithValue("id", card.Id);
        command.Parameters.AddWithValue("title", card.Title);
        command.Parameters.AddWithValue("image_url", card.ImageUrl);
        command.Parameters.AddWithValue("description", card.Description);
        command.Parameters.AddWithValue("suit", card.Suit);
        return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
    }

    public async Task<bool> DeleteCardAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var command = _dataSource.CreateCommand("DELETE FROM cards WHERE id = @id");
        command.Parameters.AddWithValue("id", id);
        return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
    }

    public ValueTask DisposeAsync() => _dataSource.DisposeAsync();

    internal static Card ReadCard(System.Data.Common.DbDataReader reader) =>
        new(reader.GetInt32(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4));
}

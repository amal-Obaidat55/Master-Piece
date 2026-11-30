using Microsoft.Data.SqlClient;

namespace SpeakUp.Models;

public class Database(IConfiguration configuration)
{
    public SqlConnection Open()
    {
        var connection = new SqlConnection(configuration.GetConnectionString("SpeakUp"));
        try
        {
            connection.Open();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    public static SqlCommand Command(SqlConnection connection, string sql, params (string Name, object? Value)[] parameters)
    {
        var command = new SqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return command;
    }
}

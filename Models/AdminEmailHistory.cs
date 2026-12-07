namespace SpeakUp.Models;

public sealed record AdminEmailDeliveryLog(int Id, string Recipient, string Subject, string Outcome, string? Detail,
    int Attempts, DateTime LastAttempt);

public sealed record AdminEmailRetry(string Recipient, string Subject, string Body);

public partial class AdminStore
{
    public List<AdminEmailDeliveryLog> EmailHistory(int page, string? outcome) => Read("""
        SELECT d.DeliveryId,d.Recipient,b.Subject,d.Outcome,d.Detail,d.AttemptCount,d.LastAttemptAt
        FROM dbo.AdminEmailDeliveries d JOIN dbo.AdminEmailBatches b ON b.BatchId=d.BatchId
        WHERE @outcome IS NULL OR d.Outcome=@outcome
        ORDER BY d.LastAttemptAt DESC,d.DeliveryId DESC OFFSET @skip ROWS FETCH NEXT 51 ROWS ONLY
        """, r => new AdminEmailDeliveryLog(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3),
            Text(r, 4), r.GetInt32(5), r.GetDateTime(6)), ("@skip", (page - 1L) * 50), ("@outcome", outcome));

    public IReadOnlyList<int> StartEmailBatch(int admin, string subject, string body, IReadOnlyList<AccountRow> targets)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        using var batch = Database.Command(connection, """
            INSERT dbo.AdminEmailBatches (Subject,MessageBody,CreatedBy) OUTPUT inserted.BatchId VALUES (@subject,@body,@admin)
            """, ("@subject", subject), ("@body", body), ("@admin", admin));
        batch.Transaction = transaction;
        var batchId = (int)batch.ExecuteScalar()!;
        var ids = new List<int>(targets.Count);
        using var delivery = Database.Command(connection, """
            INSERT dbo.AdminEmailDeliveries (BatchId,UserId,Recipient,Outcome)
            OUTPUT inserted.DeliveryId VALUES (@batch,@user,@recipient,'sending')
            """, ("@batch", batchId), ("@user", 0), ("@recipient", ""));
        delivery.Transaction = transaction;
        delivery.Parameters["@recipient"].Size = 254;
        foreach (var target in targets)
        {
            delivery.Parameters["@user"].Value = target.Id;
            delivery.Parameters["@recipient"].Value = target.Email;
            ids.Add((int)delivery.ExecuteScalar()!);
        }
        transaction.Commit();
        return ids;
    }

    public AdminEmailRetry? StartEmailRetry(int delivery) => Read("""
        UPDATE d SET Outcome='sending',Detail=NULL,AttemptCount=AttemptCount+1,LastAttemptAt=SYSUTCDATETIME()
        OUTPUT inserted.Recipient,b.Subject,b.MessageBody
        FROM dbo.AdminEmailDeliveries d JOIN dbo.AdminEmailBatches b ON b.BatchId=d.BatchId
        JOIN dbo.Users u ON u.UserId=d.UserId AND u.IsActive=1 AND u.Email=d.Recipient
        WHERE d.DeliveryId=@id AND d.Outcome='failed'
        """, r => new AdminEmailRetry(r.GetString(0), r.GetString(1), r.GetString(2)), ("@id", delivery)).SingleOrDefault();

    public void RecordEmailDelivery(int id, EmailRecipientDelivery result) => Write("""
        UPDATE dbo.AdminEmailDeliveries SET Outcome=@outcome,Detail=@detail WHERE DeliveryId=@id AND Outcome='sending'
        """, ("@id", id), ("@outcome", result.Unconfirmed ? "unconfirmed" : result.Result == EmailSendResult.Sent ? "accepted" : "failed"),
        ("@detail", result.Result.ToString()));
}

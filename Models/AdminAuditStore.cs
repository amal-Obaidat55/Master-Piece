using Microsoft.Data.SqlClient;

namespace SpeakUp.Models;

public sealed class AdminAuditStore(Database database,ILogger<AdminAuditStore> logger)
{
    public bool Ready()
    {
        using var c=database.Open();using var q=Database.Command(c,"SELECT CASE WHEN OBJECT_ID('dbo.AdminAuditEvents','U') IS NOT NULL THEN 1 ELSE 0 END");
        return (int)q.ExecuteScalar()! == 1;
    }
    // Fixed, server-owned metadata only. Never pass form content, credentials, CV text or external payloads.
    public void TryAppend(int? actor,string role,string action,string targetType,string targetId,string summary,string? eventKey=null,string outcome="success")
    {
        if(outcome is not ("success" or "failed"))throw new ArgumentOutOfRangeException(nameof(outcome));
        try
        {
            using var c=database.Open();
            using var q=Database.Command(c,"""
                IF OBJECT_ID('dbo.AdminAuditEvents','U') IS NOT NULL
                    INSERT dbo.AdminAuditEvents(ActorUserId,ActorRole,Action,TargetType,TargetId,Outcome,Summary,EventKey)
                    VALUES(@actor,@role,@action,@type,@id,@outcome,@summary,@key)
                """,("@actor",actor),("@role",role),("@action",action),("@type",targetType),
                ("@id",targetId),("@summary",summary),("@key",eventKey),("@outcome",outcome));
            q.ExecuteNonQuery();
        }
        catch(SqlException error) when(error.Number is 2601 or 2627) { /* Stable event key: already recorded. */ }
        catch(SqlException error) { logger.LogWarning("Audit event {Action} could not be recorded (SQL {Number}).",action,error.Number); }
    }
    public AdminAuditPage Events(string? action,string? outcome,string? query,DateTime? from,DateTime? to,int page)
    {
        action=action is {Length:>0 and <=64} && action.All(ch=>char.IsLetterOrDigit(ch)||ch is '.' or '_')?action:"";
        outcome=outcome is "success" or "failed"?outcome:"";
        query=query?.Trim()??"";if(query.Length>100)query=query[..100];
        var start=from?.Date;var end=to?.Date.AddDays(1);
        var fromText=from?.ToString("yyyy-MM-dd")??"";var toText=to?.ToString("yyyy-MM-dd")??"";
        if(!Ready())return new(false,action,outcome,query,fromText,toText,1,1,0,0,0,[]);
        using var c=database.Open();
        const string where=" WHERE (@from IS NULL OR OccurredAt>=@from) AND (@to IS NULL OR OccurredAt<@to) AND (@action='' OR Action=@action) AND (@outcome='' OR Outcome=@outcome) AND (@q='' OR Action LIKE @search OR TargetType LIKE @search OR TargetId LIKE @search)";
        var args=new (string,object?)[]{("@from",start),("@to",end),("@action",action),("@outcome",outcome),("@q",query),("@search","%"+query.Replace("[","[[]").Replace("%","[%]").Replace("_","[_]")+"%")};
        using var summary=Database.Command(c,"SELECT COUNT(*),COUNT(CASE WHEN Outcome='success' THEN 1 END),COUNT(CASE WHEN Outcome='failed' THEN 1 END) FROM dbo.AdminAuditEvents"+where,args);
        int total,successful,failed;using(var r=summary.ExecuteReader()){r.Read();total=r.GetInt32(0);successful=r.GetInt32(1);failed=r.GetInt32(2);}
        const int size=25;var pages=Math.Max(1,(total+size-1)/size);page=Math.Clamp(page,1,pages);
        var items=new List<AdminAuditRow>();
        using(var q=Database.Command(c,"""
            SELECT EventId,OccurredAt,ActorUserId,ActorRole,Action,TargetType,TargetId,Outcome,Summary
            FROM dbo.AdminAuditEvents
            """+where+" ORDER BY OccurredAt DESC,EventId DESC OFFSET @skip ROWS FETCH NEXT @size ROWS ONLY",
            [..args,("@skip",(page-1)*size),("@size",size)]))
        using(var r=q.ExecuteReader())while(r.Read())items.Add(new(r.GetInt64(0),DateTime.SpecifyKind(r.GetDateTime(1),DateTimeKind.Utc),
            r.IsDBNull(2)?null:r.GetInt32(2),r.GetString(3),r.GetString(4),r.GetString(5),r.GetString(6),r.GetString(7),r.GetString(8)));
        return new(true,action,outcome,query,fromText,toText,page,pages,total,successful,failed,items);
    }
}

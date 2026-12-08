namespace SpeakUp.Models;

public sealed record PasswordResetPage(string? Token = null, bool Valid = false, bool Completed = false, string? Error = null);

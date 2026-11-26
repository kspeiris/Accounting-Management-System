namespace AccountingSystem.Domain;

public sealed class SourceNote : CompanyRecord
{
    public int DocumentId { get; set; }
    public int JournalId { get; set; }
    public string Number { get; set; } = "";
    public string Key { get; set; } = "";
    public string Reason { get; set; } = "";
    public string? Reference { get; set; }
    public DateOnly Date { get; set; }
    public DateOnly? ReversedDate { get; set; }
    public long Amount { get; set; }
    public List<SourceNoteLine> Lines { get; set; } = [];
}

public sealed class SourceNoteLine
{
    public int Id { get; set; }
    public int SourceNoteId { get; set; }
    public int DocumentLineId { get; set; }
    public long Net { get; set; }
    public long Tax { get; set; }
}

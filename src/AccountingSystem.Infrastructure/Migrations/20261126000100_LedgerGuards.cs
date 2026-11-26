using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingSystem.Infrastructure.Migrations;

[DbContext(typeof(BooksDb))]
[Migration("20261126000100_LedgerGuards")]
public sealed class LedgerGuards : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TRIGGER TR_Journals_StartDraft BEFORE INSERT ON Journals
            WHEN NEW.Status = 2
            BEGIN
              SELECT RAISE(ABORT, 'Journal must be created before it is posted.');
            END;
            CREATE TRIGGER TR_Journals_PostBalanced BEFORE UPDATE OF Status ON Journals
            WHEN NEW.Status = 2 AND OLD.Status <> 2
            BEGIN
              SELECT RAISE(ABORT, 'Journal is missing an open period.')
              WHERE NOT EXISTS (SELECT 1 FROM Periods WHERE CompanyId = NEW.CompanyId
                AND NEW.Date BETWEEN Start AND End AND Locked = 0);
              SELECT RAISE(ABORT, 'Journal is not balanced.')
              WHERE (SELECT COUNT(*) FROM JournalLines WHERE JournalId = NEW.Id) < 2
                OR (SELECT SUM(Debit - Credit) FROM JournalLines WHERE JournalId = NEW.Id) <> 0;
              SELECT RAISE(ABORT, 'Journal line belongs to another company.')
              WHERE EXISTS (SELECT 1 FROM JournalLines l JOIN Accounts a ON a.Id = l.AccountId
                WHERE l.JournalId = NEW.Id AND a.CompanyId <> NEW.CompanyId);
            END;
            CREATE TRIGGER TR_Journals_KeepPosted BEFORE UPDATE ON Journals
            WHEN OLD.Status = 2
            BEGIN
              SELECT RAISE(ABORT, 'Posted journals are immutable.');
            END;
            CREATE TRIGGER TR_Journals_DeletePosted BEFORE DELETE ON Journals
            WHEN OLD.Status = 2
            BEGIN
              SELECT RAISE(ABORT, 'Posted journals are immutable.');
            END;
            CREATE TRIGGER TR_JournalLines_InsertPosted BEFORE INSERT ON JournalLines
            WHEN EXISTS (SELECT 1 FROM Journals WHERE Id = NEW.JournalId AND Status = 2)
            BEGIN
              SELECT RAISE(ABORT, 'Posted journal lines are immutable.');
            END;
            CREATE TRIGGER TR_JournalLines_UpdatePosted BEFORE UPDATE ON JournalLines
            WHEN EXISTS (SELECT 1 FROM Journals WHERE Id IN (OLD.JournalId, NEW.JournalId) AND Status = 2)
            BEGIN
              SELECT RAISE(ABORT, 'Posted journal lines are immutable.');
            END;
            CREATE TRIGGER TR_JournalLines_DeletePosted BEFORE DELETE ON JournalLines
            WHEN EXISTS (SELECT 1 FROM Journals WHERE Id = OLD.JournalId AND Status = 2)
            BEGIN
              SELECT RAISE(ABORT, 'Posted journal lines are immutable.');
            END;
            CREATE TRIGGER TR_Audit_Keep BEFORE UPDATE ON Audit
            BEGIN
              SELECT RAISE(ABORT, 'Audit entries are immutable.');
            END;
            CREATE TRIGGER TR_Audit_Delete BEFORE DELETE ON Audit
            BEGIN
              SELECT RAISE(ABORT, 'Audit entries are immutable.');
            END;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP TRIGGER TR_Journals_StartDraft;
            DROP TRIGGER TR_Journals_PostBalanced;
            DROP TRIGGER TR_Journals_KeepPosted;
            DROP TRIGGER TR_Journals_DeletePosted;
            DROP TRIGGER TR_JournalLines_InsertPosted;
            DROP TRIGGER TR_JournalLines_UpdatePosted;
            DROP TRIGGER TR_JournalLines_DeletePosted;
            DROP TRIGGER TR_Audit_Keep;
            DROP TRIGGER TR_Audit_Delete;
            """);
    }
}

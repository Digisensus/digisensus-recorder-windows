using Microsoft.Data.Sqlite;

namespace DigisensusRecorder.Core;

public sealed partial class AppDatabase
{
    internal static readonly IReadOnlyList<(string Identifier, string[] Statements)> Migrations =
    [
        ("v1 recordings, transcripts, embeddings",
        [
            """
            CREATE TABLE "recording" ("id" INTEGER PRIMARY KEY AUTOINCREMENT, "fileName" TEXT NOT NULL UNIQUE, "startedAt" DATETIME NOT NULL, "duration" DOUBLE, "sourceLabel" TEXT, "sourceBundleID" TEXT, "autoStarted" BOOLEAN NOT NULL DEFAULT 0, "format" TEXT NOT NULL, "sizeBytes" INTEGER NOT NULL DEFAULT 0, "title" TEXT, "notes" TEXT, "transcriptStatus" TEXT NOT NULL DEFAULT 'none', "transcriptLanguage" TEXT, "transcriptModel" TEXT, "fileMissing" BOOLEAN NOT NULL DEFAULT 0)
            """,
            """
            CREATE INDEX "recording_on_startedAt" ON "recording"("startedAt")
            """,
            """
            CREATE TABLE "transcriptSegment" ("id" INTEGER PRIMARY KEY AUTOINCREMENT, "recordingId" INTEGER NOT NULL REFERENCES "recording"("id") ON DELETE CASCADE, "channel" INTEGER NOT NULL, "startTime" DOUBLE NOT NULL, "endTime" DOUBLE NOT NULL, "text" TEXT NOT NULL, "confidence" DOUBLE)
            """,
            """
            CREATE INDEX "transcriptSegment_on_recordingId" ON "transcriptSegment"("recordingId")
            """,
            """
            CREATE INDEX "transcriptSegment_timeline" ON "transcriptSegment"("recordingId", "startTime")
            """,
            """
            CREATE VIRTUAL TABLE "transcriptSegment_ft" USING fts5(text, tokenize='''unicode61'' ''remove_diacritics'' ''2''', content='transcriptSegment', content_rowid='id')
            """,
            """
            CREATE TRIGGER "__transcriptSegment_ft_ai" AFTER INSERT ON "transcriptSegment" BEGIN
                INSERT INTO "transcriptSegment_ft"("rowid", "text") VALUES (new."id", new."text");
            END
            """,
            """
            CREATE TRIGGER "__transcriptSegment_ft_ad" AFTER DELETE ON "transcriptSegment" BEGIN
                INSERT INTO "transcriptSegment_ft"("transcriptSegment_ft", "rowid", "text") VALUES('delete', old."id", old."text");
            END
            """,
            """
            CREATE TRIGGER "__transcriptSegment_ft_au" AFTER UPDATE ON "transcriptSegment" BEGIN
                INSERT INTO "transcriptSegment_ft"("transcriptSegment_ft", "rowid", "text") VALUES('delete', old."id", old."text");
                INSERT INTO "transcriptSegment_ft"("rowid", "text") VALUES (new."id", new."text");
            END
            """,
            """
            INSERT INTO "transcriptSegment_ft"("transcriptSegment_ft") VALUES('rebuild')
            """,
            """
            CREATE TABLE "transcriptEmbedding" ("id" INTEGER PRIMARY KEY AUTOINCREMENT, "recordingId" INTEGER NOT NULL REFERENCES "recording"("id") ON DELETE CASCADE, "startSegmentId" INTEGER REFERENCES "transcriptSegment"("id") ON DELETE SET NULL, "endSegmentId" INTEGER REFERENCES "transcriptSegment"("id") ON DELETE SET NULL, "startTime" DOUBLE NOT NULL, "endTime" DOUBLE NOT NULL, "text" TEXT NOT NULL, "model" TEXT NOT NULL, "dimensions" INTEGER NOT NULL, "vector" BLOB NOT NULL)
            """,
            """
            CREATE INDEX "transcriptEmbedding_on_recordingId" ON "transcriptEmbedding"("recordingId")
            """,
            """
            CREATE INDEX "transcriptEmbedding_model" ON "transcriptEmbedding"("model", "recordingId")
            """,
        ]),
        ("v2 call summaries",
        [
            """ALTER TABLE "recording" ADD COLUMN "summaryShort" TEXT""",
            """ALTER TABLE "recording" ADD COLUMN "summaryLong" TEXT""",
            """ALTER TABLE "recording" ADD COLUMN "summaryModel" TEXT""",
        ]),
        ("v3 topics, points and tags",
        [
            """ALTER TABLE "recording" ADD COLUMN "summaryTopic" TEXT""",
            """ALTER TABLE "recording" ADD COLUMN "summaryPoints" TEXT""",
            """ALTER TABLE "recording" ADD COLUMN "tags" TEXT NOT NULL DEFAULT '[]'""",
        ]),
        ("v4 transcription jobs",
        [
            """ALTER TABLE "recording" ADD COLUMN "transcriptJobID" TEXT""",
            """ALTER TABLE "recording" ADD COLUMN "transcriptJobStartedAt" DATETIME""",
            """ALTER TABLE "recording" ADD COLUMN "transcriptJobPolls" INTEGER NOT NULL DEFAULT 0""",
        ]),
        ("v5 drop embeddings",
        [
            """DROP TABLE "transcriptEmbedding" """,
        ]),
        ("v6 agreements",
        [
            """
            CREATE TABLE "agreement" ("id" INTEGER PRIMARY KEY AUTOINCREMENT, "recordingId" INTEGER NOT NULL REFERENCES "recording"("id") ON DELETE CASCADE, "title" TEXT NOT NULL, "kind" TEXT NOT NULL, "owner" TEXT, "day" TEXT NOT NULL, "time" TEXT, "durationMinutes" INTEGER, "quote" TEXT, "atSeconds" DOUBLE, "status" TEXT NOT NULL DEFAULT 'suggested')
            """,
            """
            CREATE INDEX "agreement_on_recordingId" ON "agreement"("recordingId")
            """,
        ]),
        ("v7 decisions and actions",
        [
            """ALTER TABLE "recording" ADD COLUMN "summaryDecisions" TEXT""",
            """ALTER TABLE "recording" ADD COLUMN "summaryActions" TEXT""",
        ]),
        ("v8 speakers",
        [
            """ALTER TABLE "transcriptSegment" ADD COLUMN "speaker" INTEGER""",
            """ALTER TABLE "recording" ADD COLUMN "speakers" TEXT""",
        ]),
        ("v9 submissions",
        [
            """ALTER TABLE "recording" ADD COLUMN "submissionStatus" TEXT NOT NULL DEFAULT 'none'""",
            """ALTER TABLE "recording" ADD COLUMN "submittedAt" DATETIME""",
            """ALTER TABLE "recording" ADD COLUMN "submissionError" TEXT""",
            """ALTER TABLE "recording" ADD COLUMN "submissionKey" TEXT""",
        ]),
    ];

    private void Migrate()
    {
        Run(connection, "CREATE TABLE IF NOT EXISTS grdb_migrations (identifier TEXT NOT NULL PRIMARY KEY)");
        var applied = AppliedMigrations();
        foreach (var (identifier, statements) in Migrations)
        {
            if (applied.Contains(identifier)) continue;
            RunWithDeferredForeignKeyChecks(identifier, statements);
        }
    }

    internal IReadOnlyList<string> AppliedMigrations()
    {
        lock (gate)
        {
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT identifier FROM grdb_migrations ORDER BY rowid";
            using var reader = command.ExecuteReader();
            var identifiers = new List<string>();
            while (reader.Read()) identifiers.Add(reader.GetString(0));
            return identifiers;
        }
    }

    private void RunWithDeferredForeignKeyChecks(string identifier, string[] statements)
    {
        Run(connection, "PRAGMA foreign_keys = OFF");
        try
        {
            using var transaction = connection.BeginTransaction();
            foreach (var statement in statements)
            {
                using var step = connection.CreateCommand();
                step.Transaction = transaction;
                step.CommandText = statement.Trim().ReplaceLineEndings("\n");
                step.ExecuteNonQuery();
            }
            using (var mark = connection.CreateCommand())
            {
                mark.Transaction = transaction;
                mark.CommandText = "INSERT INTO grdb_migrations (identifier) VALUES ($identifier)";
                mark.Parameters.AddWithValue("$identifier", identifier);
                mark.ExecuteNonQuery();
            }
            using (var check = connection.CreateCommand())
            {
                check.Transaction = transaction;
                check.CommandText = "PRAGMA foreign_key_check";
                using var violations = check.ExecuteReader();
                if (violations.Read())
                {
                    throw new SqliteException($"Migration \"{identifier}\" left a foreign key violation in {violations.GetString(0)}.", 19);
                }
            }
            transaction.Commit();
        }
        finally
        {
            Run(connection, "PRAGMA foreign_keys = ON");
        }
    }
}

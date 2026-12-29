namespace DigisensusRecorder.Core.Tests;

public class MigrationTests
{
    private static readonly string[] SwiftMigrations =
    [
        "v1 recordings, transcripts, embeddings",
        "v2 call summaries",
        "v3 topics, points and tags",
        "v4 transcription jobs",
        "v5 drop embeddings",
        "v6 agreements",
        "v7 decisions and actions",
        "v8 speakers",
        "v9 submissions",
    ];

    private static readonly string[] SwiftSchema =
    [
        """table|grdb_migrations|grdb_migrations|CREATE TABLE grdb_migrations (identifier TEXT NOT NULL PRIMARY KEY)""",
        """index|sqlite_autoindex_grdb_migrations_1|grdb_migrations|""",
        """table|recording|recording|CREATE TABLE "recording" ("id" INTEGER PRIMARY KEY AUTOINCREMENT, "fileName" TEXT NOT NULL UNIQUE, "startedAt" DATETIME NOT NULL, "duration" DOUBLE, "sourceLabel" TEXT, "sourceBundleID" TEXT, "autoStarted" BOOLEAN NOT NULL DEFAULT 0, "format" TEXT NOT NULL, "sizeBytes" INTEGER NOT NULL DEFAULT 0, "title" TEXT, "notes" TEXT, "transcriptStatus" TEXT NOT NULL DEFAULT 'none', "transcriptLanguage" TEXT, "transcriptModel" TEXT, "fileMissing" BOOLEAN NOT NULL DEFAULT 0, "summaryShort" TEXT, "summaryLong" TEXT, "summaryModel" TEXT, "summaryTopic" TEXT, "summaryPoints" TEXT, "tags" TEXT NOT NULL DEFAULT '[]', "transcriptJobID" TEXT, "transcriptJobStartedAt" DATETIME, "transcriptJobPolls" INTEGER NOT NULL DEFAULT 0, "summaryDecisions" TEXT, "summaryActions" TEXT, "speakers" TEXT, "submissionStatus" TEXT NOT NULL DEFAULT 'none', "submittedAt" DATETIME, "submissionError" TEXT, "submissionKey" TEXT)""",
        """index|sqlite_autoindex_recording_1|recording|""",
        """table|sqlite_sequence|sqlite_sequence|CREATE TABLE sqlite_sequence(name,seq)""",
        """index|recording_on_startedAt|recording|CREATE INDEX "recording_on_startedAt" ON "recording"("startedAt")""",
        """table|transcriptSegment|transcriptSegment|CREATE TABLE "transcriptSegment" ("id" INTEGER PRIMARY KEY AUTOINCREMENT, "recordingId" INTEGER NOT NULL REFERENCES "recording"("id") ON DELETE CASCADE, "channel" INTEGER NOT NULL, "startTime" DOUBLE NOT NULL, "endTime" DOUBLE NOT NULL, "text" TEXT NOT NULL, "confidence" DOUBLE, "speaker" INTEGER)""",
        """index|transcriptSegment_on_recordingId|transcriptSegment|CREATE INDEX "transcriptSegment_on_recordingId" ON "transcriptSegment"("recordingId")""",
        """index|transcriptSegment_timeline|transcriptSegment|CREATE INDEX "transcriptSegment_timeline" ON "transcriptSegment"("recordingId", "startTime")""",
        """table|transcriptSegment_ft|transcriptSegment_ft|CREATE VIRTUAL TABLE "transcriptSegment_ft" USING fts5(text, tokenize='''unicode61'' ''remove_diacritics'' ''2''', content='transcriptSegment', content_rowid='id')""",
        """table|transcriptSegment_ft_data|transcriptSegment_ft_data|CREATE TABLE 'transcriptSegment_ft_data'(id INTEGER PRIMARY KEY, block BLOB)""",
        """table|transcriptSegment_ft_idx|transcriptSegment_ft_idx|CREATE TABLE 'transcriptSegment_ft_idx'(segid, term, pgno, PRIMARY KEY(segid, term)) WITHOUT ROWID""",
        """table|transcriptSegment_ft_docsize|transcriptSegment_ft_docsize|CREATE TABLE 'transcriptSegment_ft_docsize'(id INTEGER PRIMARY KEY, sz BLOB)""",
        """table|transcriptSegment_ft_config|transcriptSegment_ft_config|CREATE TABLE 'transcriptSegment_ft_config'(k PRIMARY KEY, v) WITHOUT ROWID""",
        """
        trigger|__transcriptSegment_ft_ai|transcriptSegment|CREATE TRIGGER "__transcriptSegment_ft_ai" AFTER INSERT ON "transcriptSegment" BEGIN
            INSERT INTO "transcriptSegment_ft"("rowid", "text") VALUES (new."id", new."text");
        END
        """,
        """
        trigger|__transcriptSegment_ft_ad|transcriptSegment|CREATE TRIGGER "__transcriptSegment_ft_ad" AFTER DELETE ON "transcriptSegment" BEGIN
            INSERT INTO "transcriptSegment_ft"("transcriptSegment_ft", "rowid", "text") VALUES('delete', old."id", old."text");
        END
        """,
        """
        trigger|__transcriptSegment_ft_au|transcriptSegment|CREATE TRIGGER "__transcriptSegment_ft_au" AFTER UPDATE ON "transcriptSegment" BEGIN
            INSERT INTO "transcriptSegment_ft"("transcriptSegment_ft", "rowid", "text") VALUES('delete', old."id", old."text");
            INSERT INTO "transcriptSegment_ft"("rowid", "text") VALUES (new."id", new."text");
        END
        """,
        """table|agreement|agreement|CREATE TABLE "agreement" ("id" INTEGER PRIMARY KEY AUTOINCREMENT, "recordingId" INTEGER NOT NULL REFERENCES "recording"("id") ON DELETE CASCADE, "title" TEXT NOT NULL, "kind" TEXT NOT NULL, "owner" TEXT, "day" TEXT NOT NULL, "time" TEXT, "durationMinutes" INTEGER, "quote" TEXT, "atSeconds" DOUBLE, "status" TEXT NOT NULL DEFAULT 'suggested')""",
        """index|agreement_on_recordingId|agreement|CREATE INDEX "agreement_on_recordingId" ON "agreement"("recordingId")""",
    ];

    private static readonly Dictionary<string, string[]> SwiftColumns = new()
    {
        ["grdb_migrations"] = ["identifier TEXT NOT NULL PK"],
        ["recording"] =
        [
            "id INTEGER PK", "fileName TEXT NOT NULL", "startedAt DATETIME NOT NULL", "duration DOUBLE", "sourceLabel TEXT",
            "sourceBundleID TEXT", "autoStarted BOOLEAN NOT NULL DEFAULT 0", "format TEXT NOT NULL",
            "sizeBytes INTEGER NOT NULL DEFAULT 0", "title TEXT", "notes TEXT", "transcriptStatus TEXT NOT NULL DEFAULT 'none'",
            "transcriptLanguage TEXT", "transcriptModel TEXT", "fileMissing BOOLEAN NOT NULL DEFAULT 0", "summaryShort TEXT",
            "summaryLong TEXT", "summaryModel TEXT", "summaryTopic TEXT", "summaryPoints TEXT", "tags TEXT NOT NULL DEFAULT '[]'",
            "transcriptJobID TEXT", "transcriptJobStartedAt DATETIME", "transcriptJobPolls INTEGER NOT NULL DEFAULT 0",
            "summaryDecisions TEXT", "summaryActions TEXT", "speakers TEXT",
            "submissionStatus TEXT NOT NULL DEFAULT 'none'", "submittedAt DATETIME", "submissionError TEXT", "submissionKey TEXT",
        ],
        ["transcriptSegment"] =
        [
            "id INTEGER PK", "recordingId INTEGER NOT NULL", "channel INTEGER NOT NULL", "startTime DOUBLE NOT NULL",
            "endTime DOUBLE NOT NULL", "text TEXT NOT NULL", "confidence DOUBLE", "speaker INTEGER",
        ],
        ["agreement"] =
        [
            "id INTEGER PK", "recordingId INTEGER NOT NULL", "title TEXT NOT NULL", "kind TEXT NOT NULL", "owner TEXT",
            "day TEXT NOT NULL", "time TEXT", "durationMinutes INTEGER", "quote TEXT", "atSeconds DOUBLE",
            "status TEXT NOT NULL DEFAULT 'suggested'",
        ],
    };

    private static List<string> Schema(AppDatabase database) =>
        database.Read(access => access.Fetch("SELECT type, name, tbl_name, sql FROM sqlite_master ORDER BY rowid",
            row => $"{row.Text("type")}|{row.Text("name")}|{row.Text("tbl_name")}|{row.Text("sql")}"));

    private static List<string> Columns(AppDatabase database, string table) =>
        database.Read(access => access.Fetch($"SELECT name, type, \"notnull\" AS required, dflt_value, pk FROM pragma_table_info('{table}') ORDER BY cid",
            row => string.Join(" ", new[]
            {
                row.Text("name"), row.Text("type"), row.Flag("required") ? "NOT NULL" : null,
                row.Text("dflt_value") is { } value ? $"DEFAULT {value}" : null, row.Flag("pk") ? "PK" : null,
            }.Where(part => part is not null))));

    [Fact]
    public void AllMigrationsOnAnEmptyDatabaseGiveTheSwiftSchema()
    {
        using var database = AppDatabase.InMemory();
        Assert.Equal(SwiftMigrations, database.AppliedMigrations());
        Assert.Equal(SwiftMigrations, AppDatabase.Migrations.Select(migration => migration.Identifier));
        Assert.Equal(SwiftSchema.Select(entry => entry.ReplaceLineEndings("\n")), Schema(database));
        foreach (var (table, columns) in SwiftColumns) Assert.Equal(columns, Columns(database, table));
        var tables = database.Read(access => access.Fetch(
            "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'transcriptSegment_ft%' AND name <> 'sqlite_sequence' ORDER BY name",
            row => row.Text("name")));
        Assert.Equal(SwiftColumns.Keys.Order(StringComparer.Ordinal), tables);
    }

    [Fact]
    public void ValuesAreStoredTheWayGRDBStoresThem()
    {
        using var database = AppDatabase.InMemory();
        var saved = database.SaveRecording(new Recording
        {
            FileName = "rec.ogg", StartedAt = new DateTimeOffset(2026, 11, 6, 14, 51, 50, 481, TimeSpan.FromHours(2)).AddTicks(9999),
            Duration = 60, AutoStarted = true, Format = "ogg", SizeBytes = 5,
        });
        var id = Assert.NotNull(saved.Id);
        database.SaveTranscript(id,
            [new TranscriptSegment { RecordingId = id, Channel = TranscriptChannel.Them, Speaker = 0, StartTime = 0, EndTime = 1, Text = "Labas" }],
            "lt", "test");
        database.SaveSummary(new CallSummary("One", "Two")
        {
            Tags = ["Work"],
            Decisions = [new Decision("Ship 1/2", AgreedBy: Owner.Both, AtSeconds: 184)],
            Actions = [new ActionItem("Send “offer”", Owner.You, DueDate: "2026-11-09", AtSeconds: 1.25)],
        }, "m", id);
        database.SetTranscriptJob("job", DateTimeOffset.FromUnixTimeSeconds(1_800_000_000), id);

        var stored = database.Read(access => access.Fetch(
            """
            SELECT startedAt, typeof(startedAt) AS startedType, typeof(autoStarted) AS flagType, autoStarted, typeof(duration) AS durationType,
                   tags, summaryDecisions, summaryActions, speakers, transcriptJobStartedAt, transcriptStatus
            FROM recording
            """,
            row => new[]
            {
                row.Text("startedAt"), row.Text("startedType"), row.Text("flagType"), row.Integer("autoStarted").ToString(),
                row.Text("durationType"), row.Text("tags"), row.Text("summaryDecisions"), row.Text("summaryActions"),
                row.Text("speakers"), row.Text("transcriptJobStartedAt"), row.Text("transcriptStatus"),
            }))[0];
        string?[] expected =
        [
            "2026-11-06 12:51:50.481", "text", "integer", "1", "real", """["Work"]""",
            """[{"agreedBy":"both","atSeconds":184,"text":"Ship 1\/2"}]""",
            """[{"atSeconds":1.25,"done":false,"dueDate":"2026-11-09","owner":"you","text":"Send “offer”"}]""",
            """[{"namedByYou":false,"number":0}]""", "2027-01-15 08:00:00.000", "pending",
        ];
        Assert.Equal(expected, stored);

        var read = Assert.IsType<Recording>(database.Recording(id));
        Assert.Equal(new DateTimeOffset(2026, 11, 6, 12, 51, 50, 481, TimeSpan.Zero), read.StartedAt);
        Assert.Equal([new Decision("Ship 1/2", AgreedBy: Owner.Both, AtSeconds: 184)], read.SummaryDecisions);
        Assert.Equal([new Speaker(0, null, false)], read.Speakers);
    }

    [Fact]
    public void ADatabaseFileKeepsItsRowsAndIsNotMigratedTwice()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"dsrec-core-tests-{Guid.NewGuid()}");
        try
        {
            using (var first = AppDatabase.OpenShared(folder))
            {
                Assert.False(first.IsTemporary);
                first.SaveRecording(new Recording { FileName = "rec.ogg", StartedAt = DateTimeOffset.UtcNow, Format = "ogg" });
                Assert.Equal("wal", first.Read(access => access.Fetch("PRAGMA journal_mode", row => row.Text("journal_mode")))[0]);
                first.Write(access => access.Execute("ALTER TABLE agreement ADD COLUMN calendarEventID TEXT"));
            }
            using var second = AppDatabase.Open(Path.Combine(folder, AppDatabase.FileName));
            Assert.Equal(SwiftMigrations, second.AppliedMigrations());
            var recording = Assert.Single(second.Recordings());
            second.SaveSummary(new CallSummary("One", "Two")
            {
                Agreements = [new Agreement { RecordingId = 0, Title = "Demo", Kind = AgreementKind.Meeting, Day = "2026-10-27" }],
            }, "m", recording.RowID);
            Assert.Single(second.Agreements(recording.RowID));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void DatesWrittenByOtherToolsAreRead()
    {
        Assert.Equal(new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero), DatabaseDate.Parse("2026-01-02"));
        Assert.Equal(new DateTimeOffset(2026, 1, 2, 3, 4, 0, TimeSpan.Zero), DatabaseDate.Parse("2026-01-02 03:04"));
        Assert.Equal(new DateTimeOffset(2026, 1, 2, 3, 4, 5, 600, TimeSpan.Zero), DatabaseDate.Parse("2026-01-02T03:04:05.6"));
        Assert.Equal(new DateTimeOffset(2026, 1, 2, 1, 4, 5, TimeSpan.Zero), DatabaseDate.Parse("2026-01-02 03:04:05+02:00"));
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1_800_000_000), DatabaseDate.Parse(1_800_000_000L));
        Assert.Null(DatabaseDate.Parse("yesterday"));
    }

    [Fact]
    public void ChangesToRecordingsAreAnnounced()
    {
        using var database = AppDatabase.InMemory();
        var announced = 0;
        database.RecordingsChanged += () => announced++;
        var saved = database.SaveRecording(new Recording { FileName = "rec.ogg", StartedAt = DateTimeOffset.UtcNow, Format = "ogg" });
        database.SetTags(["Work"], saved.RowID);
        _ = database.Segments(saved.RowID);
        database.SetTags(["Work"], 999);
        Assert.Equal(2, announced);
        Assert.Throws<RecordNotFoundException>(() =>
            database.SaveAgreement(new Agreement { Id = 5, RecordingId = saved.RowID, Title = "Demo", Kind = AgreementKind.Meeting, Day = "2026-10-27" }));
    }
}

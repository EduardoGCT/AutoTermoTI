using System.Text.Json;
using AutoTermo.Api.Models;
using Microsoft.Data.Sqlite;

namespace AutoTermo.Api.Data;

public sealed class SqliteDb
{
    private readonly string _connectionString;
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public SqliteDb(string dbPath)
    {
        var dir = Path.GetDirectoryName(dbPath);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared
        }.ToString();

        Initialize();
    }

    private SqliteConnection OpenConnection()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        using var pragma = conn.CreateCommand();
        pragma.CommandText = "PRAGMA journal_mode=WAL; PRAGMA foreign_keys=ON;";
        pragma.ExecuteNonQuery();
        return conn;
    }

    private void Initialize()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS tickets (
                id TEXT PRIMARY KEY,
                ticket_number INTEGER NOT NULL,
                ticket_code TEXT NOT NULL,
                ticket_date TEXT NOT NULL,
                created_at TEXT NOT NULL,
                updated_at TEXT NOT NULL,
                called_at TEXT NULL,
                completed_at TEXT NULL,
                reason TEXT NOT NULL,
                status TEXT NOT NULL,
                employee_name TEXT NOT NULL,
                role TEXT NOT NULL,
                project TEXT NOT NULL,
                notes TEXT NULL,
                primary_equipment_json TEXT NOT NULL,
                returned_equipment_json TEXT NULL
            );

            CREATE INDEX IF NOT EXISTS idx_tickets_date_status ON tickets(ticket_date, status, ticket_number);

            CREATE TABLE IF NOT EXISTS generated_terms (
                id TEXT PRIMARY KEY,
                ticket_id TEXT NOT NULL,
                term_type TEXT NOT NULL,
                docx_path TEXT NOT NULL,
                pdf_path TEXT NULL,
                file_name TEXT NOT NULL,
                created_at TEXT NOT NULL,
                FOREIGN KEY (ticket_id) REFERENCES tickets(id) ON DELETE CASCADE
            );

            CREATE INDEX IF NOT EXISTS idx_terms_ticket ON generated_terms(ticket_id);

            CREATE TABLE IF NOT EXISTS print_jobs (
                id TEXT PRIMARY KEY,
                term_id TEXT NOT NULL,
                ticket_id TEXT NOT NULL,
                ticket_code TEXT NOT NULL,
                employee_name TEXT NOT NULL,
                term_type TEXT NOT NULL,
                pdf_path TEXT NOT NULL,
                docx_path TEXT NOT NULL,
                status TEXT NOT NULL,
                target_mode TEXT NOT NULL,
                error_message TEXT NULL,
                attempts INTEGER NOT NULL DEFAULT 0,
                created_at TEXT NOT NULL,
                printed_at TEXT NULL,
                FOREIGN KEY (term_id) REFERENCES generated_terms(id) ON DELETE CASCADE,
                FOREIGN KEY (ticket_id) REFERENCES tickets(id) ON DELETE CASCADE
            );

            CREATE INDEX IF NOT EXISTS idx_print_jobs_status ON print_jobs(status, created_at);

            CREATE TABLE IF NOT EXISTS settings (
                id INTEGER PRIMARY KEY CHECK (id = 1),
                json_value TEXT NOT NULL
            );
            """;
        cmd.ExecuteNonQuery();

        using var checkSettings = conn.CreateCommand();
        checkSettings.CommandText = "SELECT COUNT(*) FROM settings WHERE id = 1;";
        var count = Convert.ToInt32(checkSettings.ExecuteScalar());
        if (count == 0)
        {
            using var insertSettings = conn.CreateCommand();
            insertSettings.CommandText = "INSERT INTO settings (id, json_value) VALUES (1, @json);";
            insertSettings.Parameters.AddWithValue("@json", JsonSerializer.Serialize(new AppSettings(), JsonOptions));
            insertSettings.ExecuteNonQuery();
        }
    }

    public async Task<AppSettings> GetSettingsAsync(CancellationToken ct = default)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT json_value FROM settings WHERE id = 1;";
        var raw = (string?)await cmd.ExecuteScalarAsync(ct);
        if (string.IsNullOrWhiteSpace(raw))
            return new AppSettings();
        return JsonSerializer.Deserialize<AppSettings>(raw, JsonOptions) ?? new AppSettings();
    }

    public async Task<AppSettings> SaveSettingsAsync(AppSettings settings, CancellationToken ct = default)
    {
        await _writeLock.WaitAsync(ct);
        try
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO settings (id, json_value) VALUES (1, @json)
                ON CONFLICT(id) DO UPDATE SET json_value = excluded.json_value;
                """;
            cmd.Parameters.AddWithValue("@json", JsonSerializer.Serialize(settings, JsonOptions));
            await cmd.ExecuteNonQueryAsync(ct);
            return settings;
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task<QueueTicket> InsertTicketAsync(QueueTicket ticketWithoutNumber, CancellationToken ct = default)
    {
        await _writeLock.WaitAsync(ct);
        try
        {
            using var conn = OpenConnection();
            using var tx = conn.BeginTransaction();

            using var seqCmd = conn.CreateCommand();
            seqCmd.Transaction = tx;
            seqCmd.CommandText = "SELECT COALESCE(MAX(ticket_number), 0) + 1 FROM tickets WHERE ticket_date = @date;";
            seqCmd.Parameters.AddWithValue("@date", ticketWithoutNumber.TicketDate);
            var nextNum = Convert.ToInt32(await seqCmd.ExecuteScalarAsync(ct));

            var ticket = ticketWithoutNumber with
            {
                TicketNumber = nextNum,
                TicketCode = $"#{nextNum:D2}"
            };

            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO tickets (
                    id, ticket_number, ticket_code, ticket_date,
                    created_at, updated_at, called_at, completed_at,
                    reason, status, employee_name, role, project, notes,
                    primary_equipment_json, returned_equipment_json
                ) VALUES (
                    @id, @ticket_number, @ticket_code, @ticket_date,
                    @created_at, @updated_at, @called_at, @completed_at,
                    @reason, @status, @employee_name, @role, @project, @notes,
                    @primary_equipment_json, @returned_equipment_json
                );
                """;
            BindTicketParameters(cmd, ticket);
            await cmd.ExecuteNonQueryAsync(ct);

            await tx.CommitAsync(ct);
            return ticket;
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task UpdateTicketAsync(QueueTicket ticket, CancellationToken ct = default)
    {
        await _writeLock.WaitAsync(ct);
        try
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                UPDATE tickets SET
                    updated_at = @updated_at,
                    called_at = @called_at,
                    completed_at = @completed_at,
                    reason = @reason,
                    status = @status,
                    employee_name = @employee_name,
                    role = @role,
                    project = @project,
                    notes = @notes,
                    primary_equipment_json = @primary_equipment_json,
                    returned_equipment_json = @returned_equipment_json
                WHERE id = @id;
                """;
            BindTicketParameters(cmd, ticket);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task<QueueTicket?> GetTicketAsync(string id, CancellationToken ct = default)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM tickets WHERE id = @id;";
        cmd.Parameters.AddWithValue("@id", id);
        using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            return null;

        var ticket = ReadTicket(reader);
        var termsMap = await GetTermsByTicketIdsAsync(conn, [ticket.Id], ct);
        if (termsMap.TryGetValue(ticket.Id, out var terms))
            ticket.GeneratedTerms = terms;

        ticket.QueuePosition = await ComputeQueuePositionAsync(conn, ticket, ct);
        return ticket;
    }

    public async Task<List<QueueTicket>> ListTicketsAsync(string? dateFilter = null, CancellationToken ct = default)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        if (!string.IsNullOrWhiteSpace(dateFilter))
        {
            cmd.CommandText = "SELECT * FROM tickets WHERE ticket_date = @date ORDER BY ticket_date DESC, ticket_number ASC;";
            cmd.Parameters.AddWithValue("@date", dateFilter);
        }
        else
        {
            cmd.CommandText = "SELECT * FROM tickets ORDER BY ticket_date DESC, ticket_number DESC LIMIT 200;";
        }

        var list = new List<QueueTicket>();
        using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
                list.Add(ReadTicket(reader));
        }

        if (list.Count == 0)
            return list;

        var termsMap = await GetTermsByTicketIdsAsync(conn, list.Select(t => t.Id).ToList(), ct);
        var waitingOrdered = list
            .Where(t => t.Status == QueueStatus.Aguardando)
            .OrderBy(t => t.TicketDate)
            .ThenBy(t => t.TicketNumber)
            .Select((t, idx) => (t.Id, Pos: idx + 1))
            .ToDictionary(x => x.Id, x => x.Pos);

        foreach (var ticket in list)
        {
            if (termsMap.TryGetValue(ticket.Id, out var terms))
                ticket.GeneratedTerms = terms;

            ticket.QueuePosition = waitingOrdered.TryGetValue(ticket.Id, out var pos) ? pos : 0;
        }

        return list;
    }

    public async Task InsertTermAsync(GeneratedTerm term, CancellationToken ct = default)
    {
        await _writeLock.WaitAsync(ct);
        try
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO generated_terms (id, ticket_id, term_type, docx_path, pdf_path, file_name, created_at)
                VALUES (@id, @ticket_id, @term_type, @docx_path, @pdf_path, @file_name, @created_at);
                """;
            cmd.Parameters.AddWithValue("@id", term.Id);
            cmd.Parameters.AddWithValue("@ticket_id", term.TicketId);
            cmd.Parameters.AddWithValue("@term_type", term.TermType.ToString());
            cmd.Parameters.AddWithValue("@docx_path", term.DocxPath);
            cmd.Parameters.AddWithValue("@pdf_path", (object?)term.PdfPath ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@file_name", term.FileName);
            cmd.Parameters.AddWithValue("@created_at", term.CreatedAt.ToString("O"));
            await cmd.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task<GeneratedTerm?> GetTermAsync(string termId, CancellationToken ct = default)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM generated_terms WHERE id = @id;";
        cmd.Parameters.AddWithValue("@id", termId);
        using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            return null;

        return new GeneratedTerm
        {
            Id = reader.GetString(reader.GetOrdinal("id")),
            TicketId = reader.GetString(reader.GetOrdinal("ticket_id")),
            TermType = Enum.Parse<TermType>(reader.GetString(reader.GetOrdinal("term_type"))),
            DocxPath = reader.GetString(reader.GetOrdinal("docx_path")),
            PdfPath = reader.IsDBNull(reader.GetOrdinal("pdf_path")) ? null : reader.GetString(reader.GetOrdinal("pdf_path")),
            FileName = reader.GetString(reader.GetOrdinal("file_name")),
            CreatedAt = DateTimeOffset.Parse(reader.GetString(reader.GetOrdinal("created_at")))
        };
    }

    public async Task InsertPrintJobAsync(PrintJob job, CancellationToken ct = default)
    {
        await _writeLock.WaitAsync(ct);
        try
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO print_jobs (
                    id, term_id, ticket_id, ticket_code, employee_name, term_type,
                    pdf_path, docx_path, status, target_mode, error_message, attempts,
                    created_at, printed_at
                ) VALUES (
                    @id, @term_id, @ticket_id, @ticket_code, @employee_name, @term_type,
                    @pdf_path, @docx_path, @status, @target_mode, @error_message, @attempts,
                    @created_at, @printed_at
                );
                """;
            cmd.Parameters.AddWithValue("@id", job.Id);
            cmd.Parameters.AddWithValue("@term_id", job.TermId);
            cmd.Parameters.AddWithValue("@ticket_id", job.TicketId);
            cmd.Parameters.AddWithValue("@ticket_code", job.TicketCode);
            cmd.Parameters.AddWithValue("@employee_name", job.EmployeeName);
            cmd.Parameters.AddWithValue("@term_type", job.TermType.ToString());
            cmd.Parameters.AddWithValue("@pdf_path", job.PdfPath);
            cmd.Parameters.AddWithValue("@docx_path", job.DocxPath);
            cmd.Parameters.AddWithValue("@status", job.Status.ToString());
            cmd.Parameters.AddWithValue("@target_mode", job.TargetMode);
            cmd.Parameters.AddWithValue("@error_message", (object?)job.ErrorMessage ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@attempts", job.Attempts);
            cmd.Parameters.AddWithValue("@created_at", job.CreatedAt.ToString("O"));
            cmd.Parameters.AddWithValue("@printed_at", job.PrintedAt.HasValue ? job.PrintedAt.Value.ToString("O") : DBNull.Value);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task UpdatePrintJobAsync(PrintJob job, CancellationToken ct = default)
    {
        await _writeLock.WaitAsync(ct);
        try
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                UPDATE print_jobs SET
                    status = @status,
                    target_mode = @target_mode,
                    error_message = @error_message,
                    attempts = @attempts,
                    printed_at = @printed_at
                WHERE id = @id;
                """;
            cmd.Parameters.AddWithValue("@id", job.Id);
            cmd.Parameters.AddWithValue("@status", job.Status.ToString());
            cmd.Parameters.AddWithValue("@target_mode", job.TargetMode);
            cmd.Parameters.AddWithValue("@error_message", (object?)job.ErrorMessage ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@attempts", job.Attempts);
            cmd.Parameters.AddWithValue("@printed_at", job.PrintedAt.HasValue ? job.PrintedAt.Value.ToString("O") : DBNull.Value);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task<PrintJob?> GetPrintJobAsync(string id, CancellationToken ct = default)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM print_jobs WHERE id = @id;";
        cmd.Parameters.AddWithValue("@id", id);
        using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            return null;
        return ReadPrintJob(reader);
    }

    public async Task<List<PrintJob>> ListPrintJobsAsync(PrintJobStatus? status = null, string? targetMode = null, int limit = 100, CancellationToken ct = default)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        var clauses = new List<string>();
        if (status.HasValue)
        {
            clauses.Add("status = @status");
            cmd.Parameters.AddWithValue("@status", status.Value.ToString());
        }
        if (!string.IsNullOrWhiteSpace(targetMode))
        {
            clauses.Add("target_mode = @target_mode");
            cmd.Parameters.AddWithValue("@target_mode", targetMode);
        }

        var where = clauses.Count > 0 ? "WHERE " + string.Join(" AND ", clauses) : string.Empty;
        var order = status == PrintJobStatus.Pending ? "ASC" : "DESC";
        cmd.CommandText = $"SELECT * FROM print_jobs {where} ORDER BY created_at {order} LIMIT @limit;";
        cmd.Parameters.AddWithValue("@limit", limit);

        var jobs = new List<PrintJob>();
        using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            jobs.Add(ReadPrintJob(reader));
        return jobs;
    }

    public async Task<PrintJob?> ClaimNextPendingPrintJobAsync(string targetMode, CancellationToken ct = default)
    {
        await _writeLock.WaitAsync(ct);
        try
        {
            using var conn = OpenConnection();
            using var tx = conn.BeginTransaction();

            using var selectCmd = conn.CreateCommand();
            selectCmd.Transaction = tx;
            selectCmd.CommandText = """
                SELECT * FROM print_jobs
                WHERE status = 'Pending' AND target_mode = @target_mode
                ORDER BY created_at ASC
                LIMIT 1;
                """;
            selectCmd.Parameters.AddWithValue("@target_mode", targetMode);

            PrintJob? job = null;
            using (var reader = await selectCmd.ExecuteReaderAsync(ct))
            {
                if (await reader.ReadAsync(ct))
                    job = ReadPrintJob(reader);
            }

            if (job is null)
                return null;

            job.Status = PrintJobStatus.Printing;
            job.Attempts += 1;

            using var updateCmd = conn.CreateCommand();
            updateCmd.Transaction = tx;
            updateCmd.CommandText = """
                UPDATE print_jobs SET status = @status, attempts = @attempts, error_message = NULL
                WHERE id = @id;
                """;
            updateCmd.Parameters.AddWithValue("@id", job.Id);
            updateCmd.Parameters.AddWithValue("@status", job.Status.ToString());
            updateCmd.Parameters.AddWithValue("@attempts", job.Attempts);
            await updateCmd.ExecuteNonQueryAsync(ct);

            await tx.CommitAsync(ct);
            return job;
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private static async Task<int> ComputeQueuePositionAsync(SqliteConnection conn, QueueTicket ticket, CancellationToken ct)
    {
        if (ticket.Status != QueueStatus.Aguardando)
            return 0;

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT COUNT(*) FROM tickets
            WHERE ticket_date = @date AND status = 'Aguardando' AND ticket_number <= @num;
            """;
        cmd.Parameters.AddWithValue("@date", ticket.TicketDate);
        cmd.Parameters.AddWithValue("@num", ticket.TicketNumber);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }

    private static async Task<Dictionary<string, List<GeneratedTerm>>> GetTermsByTicketIdsAsync(
        SqliteConnection conn,
        List<string> ticketIds,
        CancellationToken ct)
    {
        var result = new Dictionary<string, List<GeneratedTerm>>();
        if (ticketIds.Count == 0)
            return result;

        var paramNames = ticketIds.Select((_, idx) => $"@id{idx}").ToList();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            SELECT gt.*,
                (SELECT pj.status FROM print_jobs pj WHERE pj.term_id = gt.id ORDER BY pj.created_at DESC LIMIT 1) AS latest_print_status,
                (SELECT pj.error_message FROM print_jobs pj WHERE pj.term_id = gt.id ORDER BY pj.created_at DESC LIMIT 1) AS latest_print_error
            FROM generated_terms gt
            WHERE gt.ticket_id IN ({string.Join(", ", paramNames)})
            ORDER BY gt.created_at ASC;
            """;
        for (int i = 0; i < ticketIds.Count; i++)
            cmd.Parameters.AddWithValue(paramNames[i], ticketIds[i]);

        using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var latestStatusRaw = reader.IsDBNull(reader.GetOrdinal("latest_print_status"))
                ? null
                : reader.GetString(reader.GetOrdinal("latest_print_status"));

            var term = new GeneratedTerm
            {
                Id = reader.GetString(reader.GetOrdinal("id")),
                TicketId = reader.GetString(reader.GetOrdinal("ticket_id")),
                TermType = Enum.Parse<TermType>(reader.GetString(reader.GetOrdinal("term_type"))),
                DocxPath = reader.GetString(reader.GetOrdinal("docx_path")),
                PdfPath = reader.IsDBNull(reader.GetOrdinal("pdf_path")) ? null : reader.GetString(reader.GetOrdinal("pdf_path")),
                FileName = reader.GetString(reader.GetOrdinal("file_name")),
                CreatedAt = DateTimeOffset.Parse(reader.GetString(reader.GetOrdinal("created_at"))),
                LatestPrintStatus = latestStatusRaw is not null && Enum.TryParse<PrintJobStatus>(latestStatusRaw, out var parsed)
                    ? parsed
                    : PrintJobStatus.Skipped,
                LatestPrintError = reader.IsDBNull(reader.GetOrdinal("latest_print_error"))
                    ? null
                    : reader.GetString(reader.GetOrdinal("latest_print_error"))
            };

            if (!result.TryGetValue(term.TicketId, out var list))
            {
                list = [];
                result[term.TicketId] = list;
            }
            list.Add(term);
        }

        return result;
    }

    private static void BindTicketParameters(SqliteCommand cmd, QueueTicket ticket)
    {
        cmd.Parameters.AddWithValue("@id", ticket.Id);
        cmd.Parameters.AddWithValue("@ticket_number", ticket.TicketNumber);
        cmd.Parameters.AddWithValue("@ticket_code", ticket.TicketCode);
        cmd.Parameters.AddWithValue("@ticket_date", ticket.TicketDate);
        cmd.Parameters.AddWithValue("@created_at", ticket.CreatedAt.ToString("O"));
        cmd.Parameters.AddWithValue("@updated_at", ticket.UpdatedAt.ToString("O"));
        cmd.Parameters.AddWithValue("@called_at", ticket.CalledAt.HasValue ? ticket.CalledAt.Value.ToString("O") : DBNull.Value);
        cmd.Parameters.AddWithValue("@completed_at", ticket.CompletedAt.HasValue ? ticket.CompletedAt.Value.ToString("O") : DBNull.Value);
        cmd.Parameters.AddWithValue("@reason", ticket.Reason.ToString());
        cmd.Parameters.AddWithValue("@status", ticket.Status.ToString());
        cmd.Parameters.AddWithValue("@employee_name", ticket.EmployeeName);
        cmd.Parameters.AddWithValue("@role", ticket.Role);
        cmd.Parameters.AddWithValue("@project", ticket.Project);
        cmd.Parameters.AddWithValue("@notes", (object?)ticket.Notes ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@primary_equipment_json", JsonSerializer.Serialize(ticket.PrimaryEquipment, JsonOptions));
        cmd.Parameters.AddWithValue("@returned_equipment_json",
            ticket.ReturnedEquipment is null ? DBNull.Value : JsonSerializer.Serialize(ticket.ReturnedEquipment, JsonOptions));
    }

    private static QueueTicket ReadTicket(SqliteDataReader reader)
    {
        var primaryJson = reader.GetString(reader.GetOrdinal("primary_equipment_json"));
        var returnedIdx = reader.GetOrdinal("returned_equipment_json");
        var returnedJson = reader.IsDBNull(returnedIdx) ? null : reader.GetString(returnedIdx);

        return new QueueTicket
        {
            Id = reader.GetString(reader.GetOrdinal("id")),
            TicketNumber = reader.GetInt32(reader.GetOrdinal("ticket_number")),
            TicketCode = reader.GetString(reader.GetOrdinal("ticket_code")),
            TicketDate = reader.GetString(reader.GetOrdinal("ticket_date")),
            CreatedAt = DateTimeOffset.Parse(reader.GetString(reader.GetOrdinal("created_at"))),
            UpdatedAt = DateTimeOffset.Parse(reader.GetString(reader.GetOrdinal("updated_at"))),
            CalledAt = reader.IsDBNull(reader.GetOrdinal("called_at")) ? null : DateTimeOffset.Parse(reader.GetString(reader.GetOrdinal("called_at"))),
            CompletedAt = reader.IsDBNull(reader.GetOrdinal("completed_at")) ? null : DateTimeOffset.Parse(reader.GetString(reader.GetOrdinal("completed_at"))),
            Reason = Enum.Parse<VisitReason>(reader.GetString(reader.GetOrdinal("reason"))),
            Status = Enum.Parse<QueueStatus>(reader.GetString(reader.GetOrdinal("status"))),
            EmployeeName = reader.GetString(reader.GetOrdinal("employee_name")),
            Role = reader.GetString(reader.GetOrdinal("role")),
            Project = reader.GetString(reader.GetOrdinal("project")),
            Notes = reader.IsDBNull(reader.GetOrdinal("notes")) ? null : reader.GetString(reader.GetOrdinal("notes")),
            PrimaryEquipment = JsonSerializer.Deserialize<EquipmentData>(primaryJson, JsonOptions) ?? new EquipmentData(),
            ReturnedEquipment = string.IsNullOrWhiteSpace(returnedJson) ? null : JsonSerializer.Deserialize<EquipmentData>(returnedJson, JsonOptions)
        };
    }

    private static PrintJob ReadPrintJob(SqliteDataReader reader)
    {
        return new PrintJob
        {
            Id = reader.GetString(reader.GetOrdinal("id")),
            TermId = reader.GetString(reader.GetOrdinal("term_id")),
            TicketId = reader.GetString(reader.GetOrdinal("ticket_id")),
            TicketCode = reader.GetString(reader.GetOrdinal("ticket_code")),
            EmployeeName = reader.GetString(reader.GetOrdinal("employee_name")),
            TermType = Enum.Parse<TermType>(reader.GetString(reader.GetOrdinal("term_type"))),
            PdfPath = reader.GetString(reader.GetOrdinal("pdf_path")),
            DocxPath = reader.GetString(reader.GetOrdinal("docx_path")),
            Status = Enum.Parse<PrintJobStatus>(reader.GetString(reader.GetOrdinal("status"))),
            TargetMode = reader.GetString(reader.GetOrdinal("target_mode")),
            ErrorMessage = reader.IsDBNull(reader.GetOrdinal("error_message")) ? null : reader.GetString(reader.GetOrdinal("error_message")),
            Attempts = reader.GetInt32(reader.GetOrdinal("attempts")),
            CreatedAt = DateTimeOffset.Parse(reader.GetString(reader.GetOrdinal("created_at"))),
            PrintedAt = reader.IsDBNull(reader.GetOrdinal("printed_at")) ? null : DateTimeOffset.Parse(reader.GetString(reader.GetOrdinal("printed_at")))
        };
    }
}

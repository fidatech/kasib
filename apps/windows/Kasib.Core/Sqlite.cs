using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace Kasib.Data;

/// <summary>
/// A small door to SQLite without packages: on Windows the copy every Windows 10 and 11 carries
/// (winsqlite3.dll), elsewhere the system's libsqlite3 (for the tests on Linux).
/// </summary>
internal static class Native
{
    public const string Lib = "kasib_sqlite";
    public const int OK = 0, ROW = 100, DONE = 101;
    public const int INTEGER = 1, FLOAT = 2, TEXT = 3, BLOB = 4, NULL = 5;
    private static readonly IntPtr Transient = new(-1);

    static Native()
    {
        NativeLibrary.SetDllImportResolver(typeof(Native).Assembly, (name, asm, path) =>
        {
            if (name != Lib) return IntPtr.Zero;
            foreach (var candidate in OperatingSystem.IsWindows()
                         ? new[] { "winsqlite3.dll", "sqlite3.dll", "e_sqlite3.dll" }
                         : new[] { "libsqlite3.so.0", "libsqlite3.so", "libsqlite3.dylib" })
            {
                if (NativeLibrary.TryLoad(candidate, asm, path, out var h)) return h;
            }
            return IntPtr.Zero;
        });
    }

    public static void Init() { }

    [DllImport(Lib)] public static extern int sqlite3_open_v2(byte[] filename, out IntPtr db, int flags, IntPtr vfs);
    [DllImport(Lib)] public static extern int sqlite3_close_v2(IntPtr db);
    [DllImport(Lib)] public static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int nByte, out IntPtr stmt, IntPtr tail);
    [DllImport(Lib)] public static extern int sqlite3_step(IntPtr stmt);
    [DllImport(Lib)] public static extern int sqlite3_reset(IntPtr stmt);
    [DllImport(Lib)] public static extern int sqlite3_finalize(IntPtr stmt);
    [DllImport(Lib)] public static extern int sqlite3_bind_int64(IntPtr stmt, int i, long v);
    [DllImport(Lib)] public static extern int sqlite3_bind_double(IntPtr stmt, int i, double v);
    [DllImport(Lib)] public static extern int sqlite3_bind_text(IntPtr stmt, int i, byte[] v, int n, IntPtr destructor);
    [DllImport(Lib)] public static extern int sqlite3_bind_null(IntPtr stmt, int i);
    [DllImport(Lib)] public static extern int sqlite3_column_count(IntPtr stmt);
    [DllImport(Lib)] public static extern IntPtr sqlite3_column_name(IntPtr stmt, int i);
    [DllImport(Lib)] public static extern int sqlite3_column_type(IntPtr stmt, int i);
    [DllImport(Lib)] public static extern long sqlite3_column_int64(IntPtr stmt, int i);
    [DllImport(Lib)] public static extern double sqlite3_column_double(IntPtr stmt, int i);
    [DllImport(Lib)] public static extern IntPtr sqlite3_column_text(IntPtr stmt, int i);
    [DllImport(Lib)] public static extern int sqlite3_column_bytes(IntPtr stmt, int i);
    [DllImport(Lib)] public static extern IntPtr sqlite3_errmsg(IntPtr db);
    [DllImport(Lib)] public static extern long sqlite3_last_insert_rowid(IntPtr db);
    [DllImport(Lib)] public static extern int sqlite3_changes(IntPtr db);
    [DllImport(Lib)] public static extern int sqlite3_busy_timeout(IntPtr db, int ms);

    public static byte[] Utf8z(string s) => Encoding.UTF8.GetBytes(s + "\0");

    public static int BindText(IntPtr stmt, int i, string v)
    {
        var b = Encoding.UTF8.GetBytes(v);
        return sqlite3_bind_text(stmt, i, b, b.Length, Transient);
    }

    public static string? Text(IntPtr p, int n = -1)
    {
        if (p == IntPtr.Zero) return null;
        return n < 0 ? Marshal.PtrToStringUTF8(p) : Marshal.PtrToStringUTF8(p, n);
    }
}

public sealed class SqliteException(string message) : Exception(message);

/// <summary>One row: column name => value (long, double, string or null).</summary>
public sealed class Row : Dictionary<string, object?>
{
    public Row() : base(StringComparer.Ordinal) { }
    public string? S(string k) => TryGetValue(k, out var v) ? v?.ToString() : null;
    public long L(string k) => TryGetValue(k, out var v) && v != null ? Convert.ToInt64(v) : 0;
    public long? LN(string k) => TryGetValue(k, out var v) && v != null ? Convert.ToInt64(v) : null;
    public int I(string k) => (int)L(k);
    public int? IN(string k) => TryGetValue(k, out var v) && v != null ? Convert.ToInt32(v) : null;
    public bool B(string k) => L(k) != 0;
}

/// <summary>A connection with a lock: the screens and the sync use it from different threads.</summary>
public sealed class SqliteDb : IDisposable
{
    private IntPtr _db;
    private readonly object _gate = new();

    /// <summary>The file of the books.</summary>
    public string Path { get; }

    public SqliteDb(string path)
    {
        Path = path;
        Native.Init();
        // read-write | create | full mutex
        var rc = Native.sqlite3_open_v2(Native.Utf8z(path), out _db, 0x2 | 0x4 | 0x10000, IntPtr.Zero);
        if (rc != Native.OK) throw new SqliteException($"Cannot open {path} ({rc})");
        Native.sqlite3_busy_timeout(_db, 5000);
        Exec("PRAGMA journal_mode = WAL");
        Exec("PRAGMA foreign_keys = OFF");
    }

    public object Gate => _gate;

    private string Error() => Native.Text(Native.sqlite3_errmsg(_db)) ?? "SQLite error";

    private IntPtr Prepare(string sql, object?[] args)
    {
        var rc = Native.sqlite3_prepare_v2(_db, Native.Utf8z(sql), -1, out var stmt, IntPtr.Zero);
        if (rc != Native.OK) throw new SqliteException(Error() + " in: " + sql);
        for (var i = 0; i < args.Length; i++)
        {
            var a = args[i];
            var n = i + 1;
            rc = a switch
            {
                null => Native.sqlite3_bind_null(stmt, n),
                bool b => Native.sqlite3_bind_int64(stmt, n, b ? 1 : 0),
                int x => Native.sqlite3_bind_int64(stmt, n, x),
                long x => Native.sqlite3_bind_int64(stmt, n, x),
                double d => Native.sqlite3_bind_double(stmt, n, d),
                string s => Native.BindText(stmt, n, s),
                _ => Native.BindText(stmt, n, Convert.ToString(a, System.Globalization.CultureInfo.InvariantCulture) ?? ""),
            };
            if (rc != Native.OK)
            {
                Native.sqlite3_finalize(stmt);
                throw new SqliteException(Error());
            }
        }
        return stmt;
    }

    public int Exec(string sql, params object?[] args)
    {
        lock (_gate)
        {
            var stmt = Prepare(sql, args);
            try
            {
                int rc;
                while ((rc = Native.sqlite3_step(stmt)) == Native.ROW) { }
                if (rc != Native.DONE) throw new SqliteException(Error() + " in: " + sql);
                return Native.sqlite3_changes(_db);
            }
            finally { Native.sqlite3_finalize(stmt); }
        }
    }

    public List<Row> Query(string sql, params object?[] args)
    {
        lock (_gate)
        {
            var stmt = Prepare(sql, args);
            var rows = new List<Row>();
            try
            {
                var count = Native.sqlite3_column_count(stmt);
                var names = new string[count];
                for (var i = 0; i < count; i++) names[i] = Native.Text(Native.sqlite3_column_name(stmt, i)) ?? $"c{i}";
                int rc;
                while ((rc = Native.sqlite3_step(stmt)) == Native.ROW)
                {
                    var row = new Row();
                    for (var i = 0; i < count; i++)
                    {
                        row[names[i]] = Native.sqlite3_column_type(stmt, i) switch
                        {
                            Native.INTEGER => Native.sqlite3_column_int64(stmt, i),
                            Native.FLOAT => Native.sqlite3_column_double(stmt, i),
                            Native.NULL => null,
                            _ => Native.Text(Native.sqlite3_column_text(stmt, i), Native.sqlite3_column_bytes(stmt, i)),
                        };
                    }
                    rows.Add(row);
                }
                if (rc != Native.DONE) throw new SqliteException(Error() + " in: " + sql);
                return rows;
            }
            finally { Native.sqlite3_finalize(stmt); }
        }
    }

    public Row? One(string sql, params object?[] args) => Query(sql, args).FirstOrDefault();

    public long Scalar(string sql, params object?[] args)
    {
        var r = One(sql, args);
        return r == null || r.Count == 0 || r.First().Value == null ? 0 : Convert.ToInt64(r.First().Value);
    }

    /// <summary>Several statements as one: all or nothing.</summary>
    public void Transaction(Action work)
    {
        lock (_gate)
        {
            Exec("BEGIN IMMEDIATE");
            try
            {
                work();
                Exec("COMMIT");
            }
            catch
            {
                try { Exec("ROLLBACK"); } catch { /* already rolled back */ }
                throw;
            }
        }
    }

    public long LastId() => Native.sqlite3_last_insert_rowid(_db);

    public void Insert(string table, IDictionary<string, object?> values, bool replace = false)
    {
        var cols = values.Keys.ToList();
        Exec($"INSERT {(replace ? "OR REPLACE " : "")}INTO {table} ({string.Join(",", cols)}) VALUES ({string.Join(",", cols.Select(_ => "?"))})", cols.Select(c => values[c]).ToArray());
    }

    public void Dispose()
    {
        if (_db != IntPtr.Zero) Native.sqlite3_close_v2(_db);
        _db = IntPtr.Zero;
    }
}

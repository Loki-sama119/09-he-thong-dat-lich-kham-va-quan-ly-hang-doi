using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;

public class Clinic(IConfiguration config)
{
    public SqliteConnection Open()
    {
        var db = new SqliteConnection(config.GetConnectionString("Clinic"));
        db.Open();
        return db;
    }

    public void Init()
    {
        using var db = Open();
        db.Run("""
            CREATE TABLE IF NOT EXISTS Doctors(Id INTEGER PRIMARY KEY, Name TEXT, Room TEXT);
            CREATE TABLE IF NOT EXISTS Slots(Id INTEGER PRIMARY KEY, DoctorId INTEGER, Time TEXT, Capacity INTEGER);
            CREATE TABLE IF NOT EXISTS Appointments(
                Id TEXT PRIMARY KEY, Patient TEXT, SlotId INTEGER, DoctorId INTEGER,
                Ticket INTEGER, Status TEXT, UNIQUE(DoctorId, Ticket));
            CREATE TABLE IF NOT EXISTS Outbox(
                Id INTEGER PRIMARY KEY AUTOINCREMENT, Kind TEXT, AppointmentId TEXT, DoctorId INTEGER);
            INSERT OR IGNORE INTO Doctors VALUES(1,'Nguyễn Minh An','Nội tổng quát · 101'),(2,'Trần Hà My','Tai mũi họng · 202');
            INSERT OR IGNORE INTO Slots VALUES
                (11,1,'08:00',3),(12,1,'09:00',3),(13,1,'10:00',3),
                (21,2,'08:30',3),(22,2,'09:30',3),(23,2,'10:30',3);
            """);
    }
}

// Dùng tham số cho toàn bộ dữ liệu nhận từ client.
public static class Sql
{
    static SqliteCommand Command(SqliteConnection db, string sql, object[] args)
    {
        var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        for (int i = 0; i < args.Length; i++)
            cmd.Parameters.AddWithValue("$p" + i, args[i]);
        return cmd;
    }

    public static int Run(this SqliteConnection db, string sql, params object[] args)
    {
        using var cmd = Command(db, sql, args);
        return cmd.ExecuteNonQuery();
    }

    public static List<T> Read<T>(this SqliteConnection db, string sql, Func<SqliteDataReader,T> map, params object[] args)
    {
        using var cmd = Command(db, sql, args);
        using var reader = cmd.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read()) rows.Add(map(reader));
        return rows;
    }

    public static void Enqueue(this SqliteConnection db, string kind, string id, int doctor) =>
        db.Run("INSERT INTO Outbox(Kind, AppointmentId, DoctorId) VALUES($p0,$p1,$p2)", kind, id, doctor);
}

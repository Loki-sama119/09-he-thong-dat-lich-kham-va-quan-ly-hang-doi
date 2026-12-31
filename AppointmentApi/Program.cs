var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<Clinic>();
builder.Services.AddHostedService<Publisher>();
var app = builder.Build();
app.Services.GetRequiredService<Clinic>().Init();

app.MapGet("/health", () => Results.Ok());
app.MapGet("/doctors", (Clinic clinic) =>
{
    using var db = clinic.Open();
    return db.Read("SELECT Id,Name,Room FROM Doctors", r =>
        new { Id = r.GetInt32(0), Name = r.GetString(1), Room = r.GetString(2) });
});

app.MapGet("/doctors/{id:int}/slots", (int id, Clinic clinic) =>
{
    using var db = clinic.Open();
    return db.Read("""
        SELECT s.Id,s.Time,s.Capacity-count(a.Id) AS Free
        FROM Slots s LEFT JOIN Appointments a ON a.SlotId=s.Id AND a.Status!='Cancelled'
        WHERE s.DoctorId=$p0 GROUP BY s.Id HAVING Free>0 ORDER BY s.Time
        """, r => new { Id = r.GetInt32(0), Time = r.GetString(1), Free = r.GetInt32(2) }, id);
});

app.MapPost("/appointments", (Booking request, Clinic clinic) =>
{
    if (string.IsNullOrWhiteSpace(request.Patient) || request.Patient.Trim().Length > 80)
        return Results.BadRequest("Tên cần từ 1 đến 80 ký tự.");

    using var db = clinic.Open();
    // Khóa ghi trước khi kiểm tra chỗ để hai yêu cầu không lấy cùng chỗ cuối.
    using var tx = db.BeginTransaction();
    var slot = db.Read("""
        SELECT DoctorId, Capacity-(SELECT count(*) FROM Appointments WHERE SlotId=$p0 AND Status!='Cancelled')
        FROM Slots WHERE Id=$p0
        """, r => new { Doctor = r.GetInt32(0), Free = r.GetInt32(1) }, request.SlotId).SingleOrDefault();
    if (slot == null) return Results.NotFound("Không có khung giờ này.");
    if (slot.Free <= 0) return Results.Conflict("Khung giờ đã hết chỗ.");

    var id = Guid.NewGuid().ToString("N");
    db.Run("INSERT INTO Appointments VALUES($p0,$p1,$p2,$p3,NULL,'Pending')",
        id, request.Patient.Trim(), request.SlotId, slot.Doctor);
    db.Enqueue("ticket.request", id, slot.Doctor);
    tx.Commit();
    app.Logger.LogInformation("Đã ghi lịch {Id}", id);
    return Results.Created("/appointments/" + id, new { id, status = "Pending" });
});

app.MapGet("/appointments/{id}", (string id, Clinic clinic) =>
{
    id = id.ToLowerInvariant();
    using var db = clinic.Open();
    var item = db.Read("""
        SELECT a.Patient,a.DoctorId,s.Time,a.Ticket,a.Status
        FROM Appointments a JOIN Slots s ON s.Id=a.SlotId WHERE a.Id=$p0
        """, r => new { id, Patient = r.GetString(0), DoctorId = r.GetInt32(1),
            Time = r.GetString(2), Ticket = r.IsDBNull(3) ? (int?)null : r.GetInt32(3),
            Status = r.GetString(4) }, id).SingleOrDefault();
    return item == null ? Results.NotFound() : Results.Ok(item);
});

app.MapDelete("/appointments/{id}", (string id, Clinic clinic) =>
{
    id = id.ToLowerInvariant();
    using var db = clinic.Open();
    using var tx = db.BeginTransaction();
    var doctor = db.Read("SELECT DoctorId FROM Appointments WHERE Id=$p0", r => r.GetInt32(0), id).SingleOrDefault();
    if (doctor == 0) return Results.NotFound();
    if (db.Run("UPDATE Appointments SET Status='Cancelled' WHERE Id=$p0 AND Status IN ('Pending','Waiting')", id) == 0)
        return Results.Conflict("Chỉ được hủy lịch đang chờ.");
    db.Enqueue("queue.cancelled", id, doctor);
    tx.Commit();
    return Results.NoContent();
});

app.MapGet("/queues/{doctorId:int}", (int doctorId, Clinic clinic) =>
{
    using var db = clinic.Open();
    var queue = db.Read("""
        SELECT max(CASE WHEN Status='Serving' THEN Ticket END),
               count(CASE WHEN Status='Waiting' THEN 1 END)
        FROM Doctors d LEFT JOIN Appointments a ON d.Id=a.DoctorId WHERE d.Id=$p0 GROUP BY d.Id
        """, r => new { doctorId, Serving = r.IsDBNull(0) ? (int?)null : r.GetInt32(0),
            Waiting = r.GetInt32(1) }, doctorId).SingleOrDefault();
    return queue == null ? Results.NotFound() : Results.Ok(queue);
});

// Nhân viên kết thúc lượt hiện tại và gọi số nhỏ nhất còn chờ.
app.MapPost("/queues/{doctorId:int}/next", (int doctorId, Clinic clinic) =>
{
    using var db = clinic.Open();
    using var tx = db.BeginTransaction();
    var done = db.Run("UPDATE Appointments SET Status='Done' WHERE DoctorId=$p0 AND Status='Serving'", doctorId);
    var next = db.Read("""
        SELECT Id FROM Appointments WHERE DoctorId=$p0 AND Status='Waiting' ORDER BY Ticket LIMIT 1
        """, r => r.GetString(0), doctorId).SingleOrDefault();
    if (next == null && done == 0) return Results.Conflict("Chưa có lượt khám.");
    if (next != null) db.Run("UPDATE Appointments SET Status='Serving' WHERE Id=$p0", next);
    db.Enqueue("queue.serving", next ?? "", doctorId);
    tx.Commit();
    return Results.NoContent();
});

app.Run();

record Booking(string? Patient, int SlotId);


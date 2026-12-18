using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.SignalR.Client;

Console.InputEncoding = Console.OutputEncoding = Encoding.UTF8;
using var api = new HttpClient { BaseAddress = new Uri(Environment.GetEnvironmentVariable("ApiUrl")!) };
await using var hub = new HubConnectionBuilder()
    .WithUrl(Environment.GetEnvironmentVariable("HubUrl")!)
    .WithAutomaticReconnect().Build();

var watched = new HashSet<int>();
string last = "";

async Task ShowQueue(int doctor)
{
    var q = await api.GetFromJsonAsync<QueueDto>("/queues/" + doctor);
    Console.WriteLine($"  BS {doctor}  │  Đang khám: {q!.Serving?.ToString() ?? "—"}  │  Chờ: {q.Waiting}");
}

async Task ShowBooking(string id)
{
    if (!Guid.TryParseExact(id, "N", out _)) { Console.WriteLine("Mã lịch không hợp lệ."); return; }
    var a = await api.GetFromJsonAsync<Appointment>("/appointments/" + id);
    Console.WriteLine($"  {a!.Patient} · BS {a.DoctorId} · {a.Time} · Số {a.Ticket?.ToString() ?? "—"} · {a.Status}");
}

hub.On<int,string>("QueueChanged", async (doctor, kind) =>
{
    Console.WriteLine($"\n↻ BS {doctor} · {kind}");
    try
    {
        await ShowQueue(doctor);
        if (last != "") await ShowBooking(last);
    }
    catch (HttpRequestException e) { Console.WriteLine(e.Message); }
});

// Sau khi kết nối lại, SignalR cấp ConnectionId mới nên cần vào lại nhóm.
async Task Subscribe()
{
    int[] ids;
    lock (watched) ids = watched.ToArray();
    foreach (var id in ids)
    {
        await hub.InvokeAsync("Watch", id);
        await ShowQueue(id);
    }
}
hub.Reconnected += _ => Subscribe();
async Task Connect()
{
    if (hub.State != HubConnectionState.Disconnected) return;
    try { await hub.StartAsync(); await Subscribe(); }
    catch (Exception e) { Console.WriteLine("Chưa kết nối được SignalR. " + e.Message); }
}

string Ask(string label)
{
    Console.Write(label + " › ");
    return Console.ReadLine()?.Trim() ?? "";
}
async Task<Doctor[]> Doctors()
{
    var list = await api.GetFromJsonAsync<Doctor[]>("/doctors");
    foreach (var d in list!) Console.WriteLine($"  {d.Id}  {d.Name} · {d.Room}");
    return list;
}
async Task<int> ChooseDoctor()
{
    var list = await Doctors();
    int id = int.Parse(Ask("Mã bác sĩ"));
    if (!list.Any(d => d.Id == id)) throw new FormatException("Không có bác sĩ này.");
    lock (watched) watched.Add(id);
    if (hub.State == HubConnectionState.Connected) await hub.InvokeAsync("Watch", id);
    return id;
}

Console.WriteLine("╭────────────────────────────────────────╮");
Console.WriteLine("│    PHÒNG KHÁM 09   /   LỊCH KHÁM       │");
Console.WriteLine("╰────────────────────────────────────────╯");
while (true)
{
    await Connect();
    Console.WriteLine("\n1  Đặt lịch     2  Tra lịch    3  Hủy lịch");
    Console.WriteLine("4  Theo dõi     5  Gọi lượt (nhân viên)    0  Thoát");
    var choice = Ask("Chọn");
    if (choice is "0" or "") break;
    try
    {
        if (choice == "1")
        {
            int doctor = await ChooseDoctor();
            var slots = await api.GetFromJsonAsync<Slot[]>($"/doctors/{doctor}/slots");
            if (slots!.Length == 0) { Console.WriteLine("Đã kín lịch."); continue; }
            foreach (var s in slots) Console.WriteLine($"  {s.Id}  {s.Time} · còn {s.Free} chỗ");
            int slotId = int.Parse(Ask("Mã khung giờ"));
            if (!slots.Any(s => s.Id == slotId)) throw new FormatException("Khung giờ không thuộc danh sách.");
            using var result = await api.PostAsJsonAsync("/appointments", new { patient = Ask("Tên bệnh nhân"), slotId });
            if (!result.IsSuccessStatusCode) { Console.WriteLine(await result.Content.ReadAsStringAsync()); continue; }
            last = (await result.Content.ReadFromJsonAsync<Receipt>())!.Id;
            Console.WriteLine("Lưu mã lịch để tra cứu: " + last);
            await ShowBooking(last);
        }
        else if (choice is "2" or "3")
        {
            string id = Ask("Mã lịch (Enter dùng mã gần nhất)");
            if (id == "") id = last;
            await ShowBooking(id);
            if (choice == "3" && Guid.TryParseExact(id,"N",out _) && Ask("Xác nhận hủy (c/k)") == "c")
            {
                using var result = await api.DeleteAsync("/appointments/" + id);
                Console.WriteLine(result.IsSuccessStatusCode ? "Đã hủy." : await result.Content.ReadAsStringAsync());
            }
        }
        else if (choice is "4" or "5")
        {
            int id = await ChooseDoctor();
            if (choice == "5" && Ask("Kết thúc lượt hiện tại và gọi tiếp (c/k)") == "c")
            {
                using var result = await api.PostAsync($"/queues/{id}/next", null);
                if (!result.IsSuccessStatusCode) Console.WriteLine(await result.Content.ReadAsStringAsync());
            }
            await ShowQueue(id);
        }
    }
    catch (Exception e) { Console.WriteLine("Không thực hiện được. " + e.Message); }
}

record Doctor(int Id, string Name, string Room);
record Slot(int Id, string Time, int Free);
record Receipt(string Id);
record Appointment(string Patient, int DoctorId, string Time, int? Ticket, string Status);
record QueueDto(int? Serving, int Waiting);

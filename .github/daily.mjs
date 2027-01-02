// Each change is independent. Fail safely if the surrounding code has changed.
import { readFileSync, writeFileSync } from 'node:fs';
import assert from 'node:assert/strict';

const api = 'AppointmentApi/Program.cs';
const client = 'PatientClient/Program.cs';
function edit(file, anchor, replacement) {
    const source = readFileSync(file, 'utf8');
    if (source.includes(replacement)) return;
    assert.equal(source.split(anchor).length, 2, 'Check context in ' + file);
    writeFileSync(file, source.replace(anchor, () => replacement));
}
function before(file, anchor, lines) {
    edit(file, anchor, lines + '\n' + anchor);
}
const checkDoctor = '    if (db.Read("SELECT Id FROM Doctors WHERE Id=$p0", r => r.GetInt32(0), %id%).Count == 0)\n' +
    '        return Results.NotFound("Không có bác sĩ này.");';

switch (process.argv[2]) {
case '2027-01-03':
    edit(api, '    return db.Read("""\n        SELECT s.Id,s.Time',
        checkDoctor.replace('%id%', 'id') + '\n    return Results.Ok(db.Read("""\n        SELECT s.Id,s.Time');
    edit(api, 'Free = r.GetInt32(2) }, id);', 'Free = r.GetInt32(2) }, id));');
    before('test.mjs', "assert.equal((await get('/doctors/1/slots'))",
        "assert.equal((await fetch(base + '/doctors/999/slots')).status,404);");
    console.log('fix: Phân biệt bác sĩ không tồn tại với lịch đã kín');
    break;
case '2027-01-04':
    before(api, '    var done = db.Run(', checkDoctor.replace('%id%', 'doctorId'));
    before('test.mjs', "assert.equal((await book(999))",
        "assert.equal((await fetch(base + '/queues/999/next', {method:'POST'})).status,404);\n" +
        "assert.equal((await next()).status,409);");
    console.log('fix: Trả 404 khi gọi lượt cho bác sĩ không tồn tại');
    break;
case '2027-01-05':
    edit(client, '            if (choice == "3" && Guid.TryParseExact(id,"N",out _)',
        '            if (!Guid.TryParseExact(id, "N", out _)) continue;\n            last = id;\n            if (choice == "3"');
    console.log('fix: Dùng mã vừa tra cứu thành công khi nhấn Enter ở lần sau');
    break;
case '2027-01-06':
    before(api, '    using var db = clinic.Open();\n    // Khóa ghi',
        '    if (request.Patient.Any(char.IsControl))\n        return Results.BadRequest("Tên không được chứa ký tự điều khiển.");\n');
    before('test.mjs', "assert.equal((await book(11,' '))",
        "assert.equal((await book(11,'Demo\\n09')).status,400);\nassert.equal((await book(11,'A'.repeat(81))).status,400);");
    console.log('fix: Chặn ký tự điều khiển trong tên bệnh nhân trước khi hiển thị');
    break;
default:
    throw Error('Outside the scheduled dates');
}

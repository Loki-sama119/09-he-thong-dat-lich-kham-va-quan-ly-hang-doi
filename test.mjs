// Node 22+. Chạy trên bộ dữ liệu mới, có dừng tạm worker và broker.
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { setTimeout as wait } from 'node:timers/promises';

const base = 'http://127.0.0.1:' + (process.env.API_PORT || 5109);
const hub = 'ws://127.0.0.1:' + (process.env.HUB_PORT || 5209);
const compose = (...args) => execFileSync('docker', ['compose', ...args], {stdio:'inherit'});
const get = async path => (await fetch(base + path)).json();
const book = (slotId, patient='Demo') => fetch(base + '/appointments', {
    method:'POST', headers:{'Content-Type':'application/json'}, body: JSON.stringify({patient,slotId})
});
const remove = id => fetch(base + '/appointments/' + id, {method:'DELETE'});
const next = () => fetch(base + '/queues/1/next', {method:'POST'});
async function until(check) {
    for (let i=0; i<180; i++) {
        if (await check()) return;
        await wait(300);
    }
    throw Error('Quá thời gian chờ');
}
assert.equal((await get('/doctors')).length, 2);
assert.equal((await get('/doctors/1/slots'))[0]?.free, 3);
assert.equal((await book(11,' ')).status,400);
assert.equal((await book(999)).status,404);
console.log('OK • Danh mục và kiểm tra dữ liệu');

const ws = new WebSocket(hub + '/hubs/queue');
const events = [];
let ready = false;
const send = data => ws.send(JSON.stringify(data) + '\x1e');
ws.onopen = () => send({protocol:'json',version:1});
ws.onmessage = e => {
    for (const frame of e.data.split('\x1e').filter(Boolean)) {
        const m = JSON.parse(frame);
        if (!m.type) send({type:1,invocationId:'1',target:'Watch',arguments:[1]});
        if (m.type === 3 && !m.error) ready = true;
        if (m.target === 'QueueChanged') events.push(m.arguments);
    }
};
await until(() => ready);
const ping = setInterval(() => send({type:6}),10000);
try {
    let id;
    compose('stop','worker');
    try {
        id = (await (await book(11)).json()).id;
        assert.equal((await get('/appointments/'+id)).status,'Pending');
        assert.equal((await get('/appointments/'+id.toUpperCase())).id,id);
        assert.equal((await remove(id.toUpperCase())).status,204);
    } finally { compose('start','worker'); }
    const results = await Promise.all(Array.from({length:6},()=>book(11)));
    assert.deepEqual(results.map(r=>r.status).sort(),[201,201,201,409,409,409]);
    const receipts = await Promise.all(results.filter(r=>r.ok).map(r=>r.json()));
    await until(async () => (await get('/queues/1')).waiting === 3);
    const items = await Promise.all(receipts.map(a=>get('/appointments/'+a.id)));
    assert.deepEqual(items.map(a=>a.ticket).sort(),[1,2,3]);
    assert.equal((await get('/appointments/'+id)).ticket,null);
    console.log('OK • Hủy khi worker dừng, 6 yêu cầu tranh 3 chỗ, số 1–3');
    assert.equal((await next()).status,204);
    assert.equal((await get('/queues/1')).serving,1);
    assert.equal((await remove(items.find(a=>a.ticket===1).id)).status,409);
    await remove(items.find(a=>a.ticket===2).id);
    await next();
    assert.equal((await get('/queues/1')).serving,3);
    await next();
    assert.equal((await get('/queues/1')).serving,null);
    await until(()=>events.filter(e=>e[1]==='queue.serving').length>=3);
    assert.ok(events.some(e=>e[1]==='queue.assigned'));
    assert.ok(events.some(e=>e[1]==='queue.cancelled'));
    console.log('OK • Gọi lượt, bỏ qua số đã hủy, SignalR nhận đủ ba loại sự kiện');
    compose('stop','rabbitmq');
    try {
        id = (await (await book(21)).json()).id;
        assert.equal((await get('/appointments/'+id)).status,'Pending');
    } finally { compose('start','rabbitmq'); }
    await until(async () => (await get('/appointments/'+id)).ticket===1);
    await wait(1500);
    assert.ok(events.every(e=>e[0]===1));
    console.log('OK • Phục hồi broker, bác sĩ 2 có số riêng, không gửi nhầm nhóm');
} finally { clearInterval(ping); ws.close(); }

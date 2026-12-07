const fs = require('fs');
const path = require('path');
const { DatabaseSync } = require('node:sqlite');

const dir = 'C:/Users/Lenovo/Desktop/report/data';
fs.mkdirSync(dir, { recursive: true });
const file = path.join(dir, 'demo_sqlite.db');
if (fs.existsSync(file)) fs.unlinkSync(file);

const db = new DatabaseSync(file);
db.exec(`
CREATE TABLE sales_orders (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  order_no TEXT NOT NULL,
  region TEXT NOT NULL,
  customer TEXT NOT NULL,
  product TEXT NOT NULL,
  quantity INTEGER NOT NULL,
  amount REAL NOT NULL,
  order_date TEXT NOT NULL
);
`);

const regions = ['华东','华北','华南','西南','东北','华中'];
const products = ['智能手环 Pro','无线降噪耳机','机械键盘','4K 显示器','便携投影仪','平板电脑'];
const customers = ['星辰科技','云帆网络','恒信贸易','蓝海零售','锐进电子','天工制造'];

const insert = db.prepare('INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (?,?,?,?,?,?,?)');
for (let i = 1; i <= 120; i++) {
  const region = regions[i % regions.length];
  const product = products[i % products.length];
  const customer = customers[i % customers.length];
  const qty = (i % 9) + 1;
  const amount = Math.round(qty * (199 + (i % 7) * 130) * 100) / 100;
  const month = String((i % 6) + 7).padStart(2, '0');
  const day = String((i % 27) + 1).padStart(2, '0');
  insert.run(`SO${String(10000 + i)}`, region, customer, product, qty, amount, `2026-${month}-${day}`);
}

const cnt = db.prepare('SELECT COUNT(*) AS c FROM sales_orders').get();
console.log('sqlite rows =', cnt.c, 'file =', file);
db.close();

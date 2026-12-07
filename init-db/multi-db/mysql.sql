-- MySQL 演示数据（sample_business 库）
CREATE TABLE IF NOT EXISTS sales_orders (
  id INT AUTO_INCREMENT PRIMARY KEY,
  order_no VARCHAR(40) NOT NULL,
  region VARCHAR(50) NOT NULL,
  customer VARCHAR(100) NOT NULL,
  product VARCHAR(100) NOT NULL,
  quantity INT NOT NULL,
  amount DECIMAL(14,2) NOT NULL,
  order_date DATE NOT NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

DELETE FROM sales_orders;
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10001', '华北', '云帆网络', '无线降噪耳机', 2, 658.00, '2026-08-02');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10002', '华南', '恒信贸易', '机械键盘', 3, 1377.00, '2026-09-03');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10003', '西南', '蓝海零售', '4K 显示器', 4, 2356.00, '2026-10-04');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10004', '东北', '锐进电子', '便携投影仪', 5, 3595.00, '2026-11-05');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10005', '华中', '天工制造', '平板电脑', 6, 5094.00, '2026-12-06');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10006', '华东', '星辰科技', '智能手环 Pro', 7, 6853.00, '2026-07-07');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10007', '华北', '云帆网络', '无线降噪耳机', 8, 1592.00, '2026-08-08');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10008', '华南', '恒信贸易', '机械键盘', 9, 2961.00, '2026-09-09');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10009', '西南', '蓝海零售', '4K 显示器', 1, 459.00, '2026-10-10');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10010', '东北', '锐进电子', '便携投影仪', 2, 1178.00, '2026-11-11');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10011', '华中', '天工制造', '平板电脑', 3, 2157.00, '2026-12-12');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10012', '华东', '星辰科技', '智能手环 Pro', 4, 3396.00, '2026-07-13');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10013', '华北', '云帆网络', '无线降噪耳机', 5, 4895.00, '2026-08-14');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10014', '华南', '恒信贸易', '机械键盘', 6, 1194.00, '2026-09-15');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10015', '西南', '蓝海零售', '4K 显示器', 7, 2303.00, '2026-10-16');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10016', '东北', '锐进电子', '便携投影仪', 8, 3672.00, '2026-11-17');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10017', '华中', '天工制造', '平板电脑', 9, 5301.00, '2026-12-18');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10018', '华东', '星辰科技', '智能手环 Pro', 1, 719.00, '2026-07-19');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10019', '华北', '云帆网络', '无线降噪耳机', 2, 1698.00, '2026-08-20');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10020', '华南', '恒信贸易', '机械键盘', 3, 2937.00, '2026-09-21');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10021', '西南', '蓝海零售', '4K 显示器', 4, 796.00, '2026-10-22');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10022', '东北', '锐进电子', '便携投影仪', 5, 1645.00, '2026-11-23');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10023', '华中', '天工制造', '平板电脑', 6, 2754.00, '2026-12-24');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10024', '华东', '星辰科技', '智能手环 Pro', 7, 4123.00, '2026-07-25');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10025', '华北', '云帆网络', '无线降噪耳机', 8, 5752.00, '2026-08-26');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10026', '华南', '恒信贸易', '机械键盘', 9, 7641.00, '2026-09-27');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10027', '西南', '蓝海零售', '4K 显示器', 1, 979.00, '2026-10-01');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10028', '东北', '锐进电子', '便携投影仪', 2, 398.00, '2026-11-02');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10029', '华中', '天工制造', '平板电脑', 3, 987.00, '2026-12-03');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10030', '华东', '星辰科技', '智能手环 Pro', 4, 1836.00, '2026-07-04');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10031', '华北', '云帆网络', '无线降噪耳机', 5, 2945.00, '2026-08-05');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10032', '华南', '恒信贸易', '机械键盘', 6, 4314.00, '2026-09-06');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10033', '西南', '蓝海零售', '4K 显示器', 7, 5943.00, '2026-10-07');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10034', '东北', '锐进电子', '便携投影仪', 8, 7832.00, '2026-11-08');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10035', '华中', '天工制造', '平板电脑', 9, 1791.00, '2026-12-09');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10036', '华东', '星辰科技', '智能手环 Pro', 1, 329.00, '2026-07-10');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10037', '华北', '云帆网络', '无线降噪耳机', 2, 918.00, '2026-08-11');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10038', '华南', '恒信贸易', '机械键盘', 3, 1767.00, '2026-09-12');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10039', '西南', '蓝海零售', '4K 显示器', 4, 2876.00, '2026-10-13');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10040', '东北', '锐进电子', '便携投影仪', 5, 4245.00, '2026-11-14');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10041', '华中', '天工制造', '平板电脑', 6, 5874.00, '2026-12-15');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10042', '华东', '星辰科技', '智能手环 Pro', 7, 1393.00, '2026-07-16');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10043', '华北', '云帆网络', '无线降噪耳机', 8, 2632.00, '2026-08-17');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10044', '华南', '恒信贸易', '机械键盘', 9, 4131.00, '2026-09-18');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10045', '西南', '蓝海零售', '4K 显示器', 1, 589.00, '2026-10-19');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10046', '东北', '锐进电子', '便携投影仪', 2, 1438.00, '2026-11-20');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10047', '华中', '天工制造', '平板电脑', 3, 2547.00, '2026-12-21');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10048', '华东', '星辰科技', '智能手环 Pro', 4, 3916.00, '2026-07-22');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10049', '华北', '云帆网络', '无线降噪耳机', 5, 995.00, '2026-08-23');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10050', '华南', '恒信贸易', '机械键盘', 6, 1974.00, '2026-09-24');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10051', '西南', '蓝海零售', '4K 显示器', 7, 3213.00, '2026-10-25');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10052', '东北', '锐进电子', '便携投影仪', 8, 4712.00, '2026-11-26');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10053', '华中', '天工制造', '平板电脑', 9, 6471.00, '2026-12-27');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10054', '华东', '星辰科技', '智能手环 Pro', 1, 849.00, '2026-07-01');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10055', '华北', '云帆网络', '无线降噪耳机', 2, 1958.00, '2026-08-02');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10056', '华南', '恒信贸易', '机械键盘', 3, 597.00, '2026-09-03');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10057', '西南', '蓝海零售', '4K 显示器', 4, 1316.00, '2026-10-04');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10058', '东北', '锐进电子', '便携投影仪', 5, 2295.00, '2026-11-05');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10059', '华中', '天工制造', '平板电脑', 6, 3534.00, '2026-12-06');
INSERT INTO sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES ('SO10060', '华东', '星辰科技', '智能手环 Pro', 7, 5033.00, '2026-07-07');

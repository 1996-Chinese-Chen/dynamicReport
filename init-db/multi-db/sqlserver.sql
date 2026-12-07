-- SQL Server 演示数据（sample_business 库）
IF OBJECT_ID('dbo.sales_orders', 'U') IS NULL
CREATE TABLE dbo.sales_orders (
  id INT IDENTITY(1,1) PRIMARY KEY,
  order_no NVARCHAR(40) NOT NULL,
  region NVARCHAR(50) NOT NULL,
  customer NVARCHAR(100) NOT NULL,
  product NVARCHAR(100) NOT NULL,
  quantity INT NOT NULL,
  amount DECIMAL(14,2) NOT NULL,
  order_date DATE NOT NULL
);
GO
DELETE FROM dbo.sales_orders;
GO
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10001', N'华北', N'云帆网络', N'无线降噪耳机', 2, 658.00, '2026-08-02');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10002', N'华南', N'恒信贸易', N'机械键盘', 3, 1377.00, '2026-09-03');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10003', N'西南', N'蓝海零售', N'4K 显示器', 4, 2356.00, '2026-10-04');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10004', N'东北', N'锐进电子', N'便携投影仪', 5, 3595.00, '2026-11-05');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10005', N'华中', N'天工制造', N'平板电脑', 6, 5094.00, '2026-12-06');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10006', N'华东', N'星辰科技', N'智能手环 Pro', 7, 6853.00, '2026-07-07');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10007', N'华北', N'云帆网络', N'无线降噪耳机', 8, 1592.00, '2026-08-08');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10008', N'华南', N'恒信贸易', N'机械键盘', 9, 2961.00, '2026-09-09');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10009', N'西南', N'蓝海零售', N'4K 显示器', 1, 459.00, '2026-10-10');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10010', N'东北', N'锐进电子', N'便携投影仪', 2, 1178.00, '2026-11-11');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10011', N'华中', N'天工制造', N'平板电脑', 3, 2157.00, '2026-12-12');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10012', N'华东', N'星辰科技', N'智能手环 Pro', 4, 3396.00, '2026-07-13');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10013', N'华北', N'云帆网络', N'无线降噪耳机', 5, 4895.00, '2026-08-14');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10014', N'华南', N'恒信贸易', N'机械键盘', 6, 1194.00, '2026-09-15');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10015', N'西南', N'蓝海零售', N'4K 显示器', 7, 2303.00, '2026-10-16');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10016', N'东北', N'锐进电子', N'便携投影仪', 8, 3672.00, '2026-11-17');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10017', N'华中', N'天工制造', N'平板电脑', 9, 5301.00, '2026-12-18');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10018', N'华东', N'星辰科技', N'智能手环 Pro', 1, 719.00, '2026-07-19');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10019', N'华北', N'云帆网络', N'无线降噪耳机', 2, 1698.00, '2026-08-20');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10020', N'华南', N'恒信贸易', N'机械键盘', 3, 2937.00, '2026-09-21');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10021', N'西南', N'蓝海零售', N'4K 显示器', 4, 796.00, '2026-10-22');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10022', N'东北', N'锐进电子', N'便携投影仪', 5, 1645.00, '2026-11-23');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10023', N'华中', N'天工制造', N'平板电脑', 6, 2754.00, '2026-12-24');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10024', N'华东', N'星辰科技', N'智能手环 Pro', 7, 4123.00, '2026-07-25');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10025', N'华北', N'云帆网络', N'无线降噪耳机', 8, 5752.00, '2026-08-26');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10026', N'华南', N'恒信贸易', N'机械键盘', 9, 7641.00, '2026-09-27');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10027', N'西南', N'蓝海零售', N'4K 显示器', 1, 979.00, '2026-10-01');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10028', N'东北', N'锐进电子', N'便携投影仪', 2, 398.00, '2026-11-02');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10029', N'华中', N'天工制造', N'平板电脑', 3, 987.00, '2026-12-03');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10030', N'华东', N'星辰科技', N'智能手环 Pro', 4, 1836.00, '2026-07-04');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10031', N'华北', N'云帆网络', N'无线降噪耳机', 5, 2945.00, '2026-08-05');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10032', N'华南', N'恒信贸易', N'机械键盘', 6, 4314.00, '2026-09-06');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10033', N'西南', N'蓝海零售', N'4K 显示器', 7, 5943.00, '2026-10-07');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10034', N'东北', N'锐进电子', N'便携投影仪', 8, 7832.00, '2026-11-08');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10035', N'华中', N'天工制造', N'平板电脑', 9, 1791.00, '2026-12-09');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10036', N'华东', N'星辰科技', N'智能手环 Pro', 1, 329.00, '2026-07-10');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10037', N'华北', N'云帆网络', N'无线降噪耳机', 2, 918.00, '2026-08-11');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10038', N'华南', N'恒信贸易', N'机械键盘', 3, 1767.00, '2026-09-12');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10039', N'西南', N'蓝海零售', N'4K 显示器', 4, 2876.00, '2026-10-13');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10040', N'东北', N'锐进电子', N'便携投影仪', 5, 4245.00, '2026-11-14');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10041', N'华中', N'天工制造', N'平板电脑', 6, 5874.00, '2026-12-15');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10042', N'华东', N'星辰科技', N'智能手环 Pro', 7, 1393.00, '2026-07-16');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10043', N'华北', N'云帆网络', N'无线降噪耳机', 8, 2632.00, '2026-08-17');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10044', N'华南', N'恒信贸易', N'机械键盘', 9, 4131.00, '2026-09-18');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10045', N'西南', N'蓝海零售', N'4K 显示器', 1, 589.00, '2026-10-19');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10046', N'东北', N'锐进电子', N'便携投影仪', 2, 1438.00, '2026-11-20');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10047', N'华中', N'天工制造', N'平板电脑', 3, 2547.00, '2026-12-21');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10048', N'华东', N'星辰科技', N'智能手环 Pro', 4, 3916.00, '2026-07-22');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10049', N'华北', N'云帆网络', N'无线降噪耳机', 5, 995.00, '2026-08-23');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10050', N'华南', N'恒信贸易', N'机械键盘', 6, 1974.00, '2026-09-24');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10051', N'西南', N'蓝海零售', N'4K 显示器', 7, 3213.00, '2026-10-25');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10052', N'东北', N'锐进电子', N'便携投影仪', 8, 4712.00, '2026-11-26');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10053', N'华中', N'天工制造', N'平板电脑', 9, 6471.00, '2026-12-27');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10054', N'华东', N'星辰科技', N'智能手环 Pro', 1, 849.00, '2026-07-01');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10055', N'华北', N'云帆网络', N'无线降噪耳机', 2, 1958.00, '2026-08-02');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10056', N'华南', N'恒信贸易', N'机械键盘', 3, 597.00, '2026-09-03');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10057', N'西南', N'蓝海零售', N'4K 显示器', 4, 1316.00, '2026-10-04');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10058', N'东北', N'锐进电子', N'便携投影仪', 5, 2295.00, '2026-11-05');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10059', N'华中', N'天工制造', N'平板电脑', 6, 3534.00, '2026-12-06');
INSERT INTO dbo.sales_orders (order_no, region, customer, product, quantity, amount, order_date) VALUES (N'SO10060', N'华东', N'星辰科技', N'智能手环 Pro', 7, 5033.00, '2026-07-07');
GO

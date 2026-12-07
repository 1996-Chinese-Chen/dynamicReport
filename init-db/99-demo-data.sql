-- 演示业务数据（在 demo_business 库中执行）
\c demo_business

CREATE TABLE IF NOT EXISTS sales_orders (
    id           SERIAL PRIMARY KEY,
    order_no     VARCHAR(40)   NOT NULL,
    region       VARCHAR(50)   NOT NULL,
    customer     VARCHAR(100)  NOT NULL,
    product      VARCHAR(100)  NOT NULL,
    category     VARCHAR(50)   NOT NULL,
    quantity     INT           NOT NULL,
    unit_price   NUMERIC(12,2) NOT NULL,
    amount       NUMERIC(14,2) NOT NULL,
    status       VARCHAR(20)   NOT NULL DEFAULT 'PAID',
    order_date   DATE          NOT NULL,
    created_at   TIMESTAMP     NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS products (
    id        SERIAL PRIMARY KEY,
    code      VARCHAR(40)  NOT NULL,
    name      VARCHAR(100) NOT NULL,
    category  VARCHAR(50)  NOT NULL,
    price     NUMERIC(12,2) NOT NULL,
    stock     INT NOT NULL DEFAULT 0
);

CREATE TABLE IF NOT EXISTS customers (
    id       SERIAL PRIMARY KEY,
    name     VARCHAR(100) NOT NULL,
    region   VARCHAR(50)  NOT NULL,
    level    VARCHAR(20)  NOT NULL DEFAULT 'NORMAL',
    phone    VARCHAR(30)
);

TRUNCATE sales_orders RESTART IDENTITY;
TRUNCATE products RESTART IDENTITY;
TRUNCATE customers RESTART IDENTITY;

INSERT INTO products (code, name, category, price, stock) VALUES
('P001','智能手环 Pro','穿戴设备',399.00,1200),
('P002','无线降噪耳机','音频设备',899.00,860),
('P003','4K 显示器 27寸','显示设备',1899.00,340),
('P004','机械键盘 87键','外设',459.00,720),
('P005','人体工学椅','办公家具',1299.00,150),
('P006','便携固态硬盘 1T','存储',629.00,950);

INSERT INTO customers (name, region, level, phone) VALUES
('星辰科技有限公司','华东','VIP','021-88880001'),
('远大贸易集团','华北','VIP','010-66660002'),
('南方电子实业','华南','NORMAL','020-77770003'),
('西部数码商行','西南','NORMAL','028-55550004'),
('中原物流股份','华中','VIP','0371-44440005'),
('东北机械制造','东北','NORMAL','024-33330006');

INSERT INTO sales_orders (order_no, region, customer, product, category, quantity, unit_price, amount, status, order_date)
SELECT
    'SO' || lpad(g::text, 6, '0'),
    (ARRAY['华东','华北','华南','西南','华中','东北'])[1 + floor(random()*6)::int],
    (ARRAY['星辰科技有限公司','远大贸易集团','南方电子实业','西部数码商行','中原物流股份','东北机械制造'])[1 + floor(random()*6)::int],
    (ARRAY['智能手环 Pro','无线降噪耳机','4K 显示器 27寸','机械键盘 87键','人体工学椅','便携固态硬盘 1T'])[1 + floor(random()*6)::int],
    (ARRAY['穿戴设备','音频设备','显示设备','外设','办公家具','存储'])[1 + floor(random()*6)::int],
    1 + floor(random()*20)::int,
    (ARRAY[399,899,1899,459,1299,629])[1 + floor(random()*6)::int]::numeric,
    0,
    (ARRAY['PAID','PAID','PAID','PAID','PENDING','REFUNDED'])[1 + floor(random()*6)::int],
    CURRENT_DATE - floor(random()*180)::int
FROM generate_series(1, 600) g;

UPDATE sales_orders SET amount = quantity * unit_price;

CREATE INDEX IF NOT EXISTS idx_sales_region ON sales_orders(region);
CREATE INDEX IF NOT EXISTS idx_sales_date ON sales_orders(order_date);

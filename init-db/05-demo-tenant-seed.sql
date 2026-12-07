-- ==============================================
-- 05 演示数据：为默认租户准备可直接体验的数据源与报表模板
-- 依赖：99-demo-db.sql / 99-demo-data.sql（demo_business 库）
-- ==============================================

-- 1) 演示数据源（指向内置 demo_business 库）
INSERT INTO data_sources (tenant_id, name, db_type, connection_string, description, is_active, created_at, updated_at)
SELECT 1,
       '演示业务库 (demo_business)',
       0,
       'Host={PGHOST};Port={PGPORT};Database=demo_business;Username=report;Password=report123',
       '内置演示库：sales_orders(600 行) / products / customers',
       TRUE, now(), now()
WHERE NOT EXISTS (
    SELECT 1 FROM data_sources WHERE tenant_id = 1 AND name = '演示业务库 (demo_business)'
);

-- 2) 模板：区域销售汇总（单个日期参数）
INSERT INTO report_templates
    (tenant_id, code, name, datasource_id, sql_content, description, category, output_type, is_active, created_at, updated_at)
SELECT 1,
       'SALES_BY_REGION',
       '区域销售汇总',
       ds.id,
       'SELECT region AS "区域",
       COUNT(*) AS "订单数",
       SUM(quantity) AS "销量",
       SUM(amount) AS "销售金额"
FROM sales_orders
WHERE order_date >= @StartDate
GROUP BY region
ORDER BY "销售金额" DESC',
       '按区域统计订单数、销量与销售金额，支持起始日期筛选',
       '销售分析',
       0,
       TRUE, now(), now()
FROM data_sources ds
WHERE ds.tenant_id = 1
  AND ds.name = '演示业务库 (demo_business)'
  AND NOT EXISTS (
      SELECT 1 FROM report_templates WHERE tenant_id = 1 AND code = 'SALES_BY_REGION'
  );

-- 3) 模板：销售明细（日期 + 区域两个参数）
INSERT INTO report_templates
    (tenant_id, code, name, datasource_id, sql_content, description, category, output_type, is_active, created_at, updated_at)
SELECT 1,
       'SALES_DETAIL',
       '销售订单明细',
       ds.id,
       'SELECT order_no AS "订单号",
       order_date AS "下单日期",
       region AS "区域",
       customer AS "客户",
       product AS "产品",
       quantity AS "数量",
       unit_price AS "单价",
       amount AS "金额",
       status AS "状态"
FROM sales_orders
WHERE order_date >= @StartDate
  AND region = @Region
ORDER BY order_date DESC, order_no',
       '按日期与区域查询销售订单明细',
       '销售分析',
       0,
       TRUE, now(), now()
FROM data_sources ds
WHERE ds.tenant_id = 1
  AND ds.name = '演示业务库 (demo_business)'
  AND NOT EXISTS (
      SELECT 1 FROM report_templates WHERE tenant_id = 1 AND code = 'SALES_DETAIL'
  );

-- 4) 模板参数
INSERT INTO template_parameters
    (tenant_id, template_id, param_name, param_type, default_value, is_required, source_type, description, sort_order)
SELECT 1, t.id, 'StartDate', 5, '2026-01-01', TRUE, 0, '统计起始日期', 1
FROM report_templates t
WHERE t.tenant_id = 1 AND t.code = 'SALES_BY_REGION'
  AND NOT EXISTS (SELECT 1 FROM template_parameters p WHERE p.template_id = t.id AND p.param_name = 'StartDate');

INSERT INTO template_parameters
    (tenant_id, template_id, param_name, param_type, default_value, is_required, source_type, description, sort_order)
SELECT 1, t.id, 'StartDate', 5, '2026-01-01', TRUE, 0, '统计起始日期', 1
FROM report_templates t
WHERE t.tenant_id = 1 AND t.code = 'SALES_DETAIL'
  AND NOT EXISTS (SELECT 1 FROM template_parameters p WHERE p.template_id = t.id AND p.param_name = 'StartDate');

INSERT INTO template_parameters
    (tenant_id, template_id, param_name, param_type, default_value, is_required, source_type, description, sort_order)
SELECT 1, t.id, 'Region', 0, '华东', TRUE, 0, '销售区域（华东/华北/华南/西南/东北/西北）', 2
FROM report_templates t
WHERE t.tenant_id = 1 AND t.code = 'SALES_DETAIL'
  AND NOT EXISTS (SELECT 1 FROM template_parameters p WHERE p.template_id = t.id AND p.param_name = 'Region');

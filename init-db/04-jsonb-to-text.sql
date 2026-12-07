-- 04: 把 jsonb 列统一改为 text
-- 原因：系统以字符串形式存取这些配置，jsonb 会导致普通驱动写入/比较类型不匹配
ALTER TABLE ai_generation_logs     ALTER COLUMN parameters      TYPE text USING parameters::text;
ALTER TABLE datasource_metadata    ALTER COLUMN extra           TYPE text USING extra::text;
ALTER TABLE report_execution_logs  ALTER COLUMN executed_params TYPE text USING executed_params::text;
ALTER TABLE report_templates       ALTER COLUMN chart_config    TYPE text USING chart_config::text;
ALTER TABLE report_templates       ALTER COLUMN sheet_configs   TYPE text USING sheet_configs::text;
ALTER TABLE report_templates       ALTER COLUMN tags            TYPE text USING tags::text;

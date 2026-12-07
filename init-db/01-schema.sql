-- ==============================================
-- Dynamic Report System — 数据库表结构
-- PostgreSQL 17
-- ==============================================

-- ========== 租户 ==========
CREATE TABLE IF NOT EXISTS tenants (
    id SERIAL PRIMARY KEY,
    code VARCHAR(50) UNIQUE NOT NULL,
    name VARCHAR(100) NOT NULL,
    logo_url VARCHAR(500),
    description TEXT,
    contact_email VARCHAR(100),
    contact_phone VARCHAR(20),
    is_active BOOLEAN DEFAULT TRUE,
    max_users INTEGER DEFAULT 100,
    max_datasources INTEGER DEFAULT 20,
    trial_end_at TIMESTAMP,
    created_at TIMESTAMP DEFAULT NOW(),
    updated_at TIMESTAMP DEFAULT NOW()
);

-- ========== 用户 ==========
CREATE TABLE IF NOT EXISTS app_users (
    id SERIAL PRIMARY KEY,
    tenant_id INTEGER REFERENCES tenants(id),   -- NULL = SuperAdmin
    username VARCHAR(50) NOT NULL,
    email VARCHAR(100) NOT NULL,
    password_hash VARCHAR(255) NOT NULL,
    display_name VARCHAR(100),
    avatar_url VARCHAR(500),
    role INTEGER NOT NULL DEFAULT 2,             -- 0=SuperAdmin 1=TenantAdmin 2=User 3=Viewer
    is_active BOOLEAN DEFAULT TRUE,
    must_change_password BOOLEAN DEFAULT FALSE,
    last_login_at TIMESTAMP,
    last_login_ip VARCHAR(50),
    created_at TIMESTAMP DEFAULT NOW(),
    updated_at TIMESTAMP DEFAULT NOW(),
    UNIQUE(tenant_id, username),
    UNIQUE(email)
);

-- ========== 数据源 ==========
CREATE TABLE IF NOT EXISTS data_sources (
    id SERIAL PRIMARY KEY,
    tenant_id INTEGER NOT NULL REFERENCES tenants(id),
    name VARCHAR(100) NOT NULL,
    db_type INTEGER NOT NULL,                    -- DbType 枚举
    connection_string TEXT NOT NULL,
    description TEXT,
    is_active BOOLEAN DEFAULT TRUE,
    created_by INTEGER REFERENCES app_users(id),
    created_at TIMESTAMP DEFAULT NOW(),
    updated_at TIMESTAMP DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS idx_data_sources_tenant ON data_sources(tenant_id);

-- ========== 数据源元数据 ==========
CREATE TABLE IF NOT EXISTS datasource_metadata (
    id BIGSERIAL PRIMARY KEY,
    tenant_id INTEGER NOT NULL REFERENCES tenants(id),
    datasource_id INTEGER NOT NULL REFERENCES data_sources(id),
    metadata_type INTEGER NOT NULL,              -- MetadataType 枚举
    schema_name VARCHAR(100),
    object_name VARCHAR(200),
    column_name VARCHAR(200),
    data_type VARCHAR(100),
    is_nullable BOOLEAN,
    column_key VARCHAR(20),
    extra JSONB,
    description TEXT,
    cached_at TIMESTAMP DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS idx_meta_tenant ON datasource_metadata(tenant_id);
CREATE INDEX IF NOT EXISTS idx_meta_ds ON datasource_metadata(datasource_id);

-- ========== 报表模板 ==========
CREATE TABLE IF NOT EXISTS report_templates (
    id SERIAL PRIMARY KEY,
    tenant_id INTEGER NOT NULL REFERENCES tenants(id),
    code VARCHAR(100) NOT NULL,
    name VARCHAR(200) NOT NULL,
    datasource_id INTEGER NOT NULL REFERENCES data_sources(id),
    sql_content TEXT NOT NULL,
    description TEXT,
    category VARCHAR(100),
    output_type INTEGER DEFAULT 0,               -- OutputType 枚举
    chart_config JSONB,
    sheet_configs JSONB,                         -- ★ 多 Sheet + Excel 样式
    tags JSONB,
    ai_prompt TEXT,
    is_ai_generated BOOLEAN DEFAULT FALSE,
    is_active BOOLEAN DEFAULT TRUE,
    created_by INTEGER REFERENCES app_users(id),
    created_at TIMESTAMP DEFAULT NOW(),
    updated_at TIMESTAMP DEFAULT NOW(),
    UNIQUE(tenant_id, code)
);

CREATE INDEX IF NOT EXISTS idx_templates_tenant ON report_templates(tenant_id);
CREATE INDEX IF NOT EXISTS idx_templates_code ON report_templates(tenant_id, code);

-- ========== 模板参数 ==========
CREATE TABLE IF NOT EXISTS template_parameters (
    id SERIAL PRIMARY KEY,
    tenant_id INTEGER NOT NULL REFERENCES tenants(id),
    template_id INTEGER NOT NULL REFERENCES report_templates(id) ON DELETE CASCADE,
    param_name VARCHAR(100) NOT NULL,
    param_type INTEGER NOT NULL,                 -- ParameterType 枚举
    default_value TEXT,
    is_required BOOLEAN DEFAULT FALSE,
    source_type INTEGER DEFAULT 0,               -- ParameterSource 枚举
    fixed_value TEXT,
    description TEXT,
    sort_order INTEGER DEFAULT 0
);

CREATE INDEX IF NOT EXISTS idx_params_template ON template_parameters(template_id);

-- ========== AI Provider 配置 ==========
CREATE TABLE IF NOT EXISTS ai_providers (
    id SERIAL PRIMARY KEY,
    tenant_id INTEGER NOT NULL REFERENCES tenants(id),
    name VARCHAR(100) NOT NULL,
    provider_type INTEGER NOT NULL,              -- AiProviderType 枚举
    endpoint_url VARCHAR(500),
    api_key TEXT,
    model_name VARCHAR(100) NOT NULL,
    max_tokens INTEGER DEFAULT 4096,
    temperature NUMERIC(3,2) DEFAULT 0.3,
    is_default BOOLEAN DEFAULT FALSE,
    is_active BOOLEAN DEFAULT TRUE,
    UNIQUE(tenant_id, name)
);

CREATE INDEX IF NOT EXISTS idx_ai_providers_tenant ON ai_providers(tenant_id);

-- ========== 报表执行日志 ==========
CREATE TABLE IF NOT EXISTS report_execution_logs (
    id BIGSERIAL PRIMARY KEY,
    tenant_id INTEGER NOT NULL REFERENCES tenants(id),
    template_id INTEGER NOT NULL REFERENCES report_templates(id),
    executed_by INTEGER REFERENCES app_users(id),
    executed_params JSONB,
    row_count INTEGER,
    execution_time_ms INTEGER,
    output_format VARCHAR(20) DEFAULT 'Json',
    status INTEGER NOT NULL,                     -- ExecutionStatus 枚举
    error_message TEXT,
    executed_at TIMESTAMP DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS idx_exec_logs_tenant ON report_execution_logs(tenant_id);
CREATE INDEX IF NOT EXISTS idx_exec_logs_time ON report_execution_logs(executed_at DESC);

-- ========== AI 生成日志 ==========
CREATE TABLE IF NOT EXISTS ai_generation_logs (
    id BIGSERIAL PRIMARY KEY,
    tenant_id INTEGER NOT NULL REFERENCES tenants(id),
    ai_provider_id INTEGER REFERENCES ai_providers(id),
    prompt TEXT,
    generated_template_id INTEGER REFERENCES report_templates(id),
    sql_preview TEXT,
    parameters JSONB,
    success BOOLEAN NOT NULL,
    error_message TEXT,
    tokens_used INTEGER,
    duration_ms INTEGER,
    created_at TIMESTAMP DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS idx_ai_gen_logs_tenant ON ai_generation_logs(tenant_id);

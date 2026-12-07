-- 03: 外部 MCP Server 配置表
CREATE TABLE IF NOT EXISTS external_mcp_servers (
    id            SERIAL PRIMARY KEY,
    tenant_id     INT NOT NULL REFERENCES tenants(id) ON DELETE CASCADE,
    name          VARCHAR(100) NOT NULL,
    transport     VARCHAR(20)  NOT NULL DEFAULT 'sse',
    endpoint_url  VARCHAR(500),
    auth_header   VARCHAR(100),
    auth_token    VARCHAR(500),
    description   VARCHAR(500),
    is_active     BOOLEAN NOT NULL DEFAULT TRUE,
    created_at    TIMESTAMP NOT NULL DEFAULT NOW(),
    updated_at    TIMESTAMP NOT NULL DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS idx_external_mcp_tenant ON external_mcp_servers(tenant_id);

-- AI Provider 增加额外字段（幂等）
ALTER TABLE ai_providers ADD COLUMN IF NOT EXISTS system_prompt TEXT;
ALTER TABLE ai_providers ADD COLUMN IF NOT EXISTS created_at TIMESTAMP NOT NULL DEFAULT NOW();
ALTER TABLE ai_providers ADD COLUMN IF NOT EXISTS updated_at TIMESTAMP NOT NULL DEFAULT NOW();

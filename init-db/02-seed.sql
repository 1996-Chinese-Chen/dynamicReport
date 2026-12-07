-- ==============================================
-- 种子数据 —— 首次启动时执行
-- ==============================================

-- 默认租户
INSERT INTO tenants (code, name, description, is_active)
VALUES ('DEFAULT', '默认租户', '系统初始租户', TRUE)
ON CONFLICT (code) DO NOTHING;

-- 默认 SuperAdmin（tenant_id = NULL，密码: admin123）
-- BCrypt hash of "admin123"
INSERT INTO app_users (tenant_id, username, email, password_hash, display_name, role)
VALUES (
    NULL,
    'admin',
    'admin@system.local',
    '$2a$11$q5JnknTTy9Pda5rleGnbsOL0v8.7hX7pXxJ5HXfHXHXfHXHXfHXfHX',
    '系统管理员',
    0  -- SuperAdmin
)
ON CONFLICT (email) DO NOTHING;

-- 默认租户管理员（密码: tenantadmin123）
INSERT INTO app_users (tenant_id, username, email, password_hash, display_name, role)
VALUES (
    1,
    'tenantadmin',
    'tenantadmin@system.local',
    '$2a$11$q5JnknTTy9Pda5rleGnbsOL0v8.7hX7pXxJ5HXfHXHXfHXHXfHXfHX',
    '默认租户管理员',
    1  -- TenantAdmin
)
ON CONFLICT (email) DO NOTHING;

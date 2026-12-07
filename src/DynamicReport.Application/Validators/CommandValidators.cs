using DynamicReport.Application.Commands.Auth;
using DynamicReport.Application.Commands.DataSource;
using DynamicReport.Application.Commands.Template;
using DynamicReport.Application.Commands.Tenant;
using FluentValidation;

namespace DynamicReport.Application.Validators;

// ============ Auth ============

public class LoginCommandValidator : AbstractValidator<LoginCommand>
{
    public LoginCommandValidator()
    {
        RuleFor(x => x.Email)
            .NotEmpty().WithMessage("邮箱不能为空")
            .EmailAddress().WithMessage("邮箱格式不正确")
            .MaximumLength(100).WithMessage("邮箱长度不能超过 100");

        RuleFor(x => x.Password)
            .NotEmpty().WithMessage("密码不能为空")
            .MinimumLength(6).WithMessage("密码至少 6 位")
            .MaximumLength(100).WithMessage("密码长度不能超过 100");
    }
}

// ============ Tenant ============

public class CreateTenantCommandValidator : AbstractValidator<CreateTenantCommand>
{
    public CreateTenantCommandValidator()
    {
        RuleFor(x => x.Code)
            .NotEmpty().WithMessage("租户编码不能为空")
            .MaximumLength(50)
            .Matches("^[A-Za-z][A-Za-z0-9_]*$").WithMessage("租户编码只能包含字母、数字、下划线，且以字母开头");

        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("租户名称不能为空")
            .MaximumLength(100);

        RuleFor(x => x.AdminEmail)
            .NotEmpty().WithMessage("管理员邮箱不能为空")
            .EmailAddress().WithMessage("管理员邮箱格式不正确");

        RuleFor(x => x.AdminPassword)
            .NotEmpty().WithMessage("管理员密码不能为空")
            .MinimumLength(6).WithMessage("管理员密码至少 6 位");

        RuleFor(x => x.MaxUsers).GreaterThan(0).WithMessage("最大用户数必须大于 0");
        RuleFor(x => x.MaxDatasources).GreaterThan(0).WithMessage("最大数据源数必须大于 0");
    }
}

public class UpdateTenantCommandValidator : AbstractValidator<UpdateTenantCommand>
{
    public UpdateTenantCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
        RuleFor(x => x.Name).NotEmpty().WithMessage("租户名称不能为空").MaximumLength(100);
        RuleFor(x => x.MaxUsers).GreaterThan(0);
        RuleFor(x => x.MaxDatasources).GreaterThan(0);
    }
}

// ============ DataSource ============

public class CreateDataSourceCommandValidator : AbstractValidator<CreateDataSourceCommand>
{
    public CreateDataSourceCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("数据源名称不能为空").MaximumLength(100);
        RuleFor(x => x.DbType).IsInEnum().WithMessage("不支持的数据库类型");
        RuleFor(x => x.ConnectionString)
            .NotEmpty().WithMessage("连接字符串不能为空")
            .MinimumLength(10).WithMessage("连接字符串过短，请检查");
    }
}

public class UpdateDataSourceCommandValidator : AbstractValidator<UpdateDataSourceCommand>
{
    public UpdateDataSourceCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        // 连接串可留空表示不修改，只有明确填写时才校验长度
        RuleFor(x => x.ConnectionString)
            .MinimumLength(10)
            .When(x => !string.IsNullOrWhiteSpace(x.ConnectionString)
                       && x.ConnectionString != "__KEEP__"
                       && !x.ConnectionString.Contains("******"))
            .WithMessage("连接字符串过短，请检查");
    }
}

public class TestConnectionCommandValidator : AbstractValidator<TestConnectionCommand>
{
    public TestConnectionCommandValidator()
    {
        RuleFor(x => x.DbType).IsInEnum();
        RuleFor(x => x.ConnectionString).NotEmpty().MinimumLength(10);
    }
}

// ============ Template ============

public class SaveTemplateCommandValidator : AbstractValidator<SaveTemplateCommand>
{
    public SaveTemplateCommandValidator()
    {
        RuleFor(x => x.Code)
            .NotEmpty().WithMessage("模板编码不能为空")
            .MaximumLength(64)
            .Matches("^[A-Za-z][A-Za-z0-9_]*$").WithMessage("模板编码只能包含字母、数字、下划线，且以字母开头");

        RuleFor(x => x.Name).NotEmpty().WithMessage("模板名称不能为空").MaximumLength(200);
        RuleFor(x => x.DataSourceId).GreaterThan(0).WithMessage("请选择数据源");
        RuleFor(x => x.SqlContent)
            .NotEmpty().WithMessage("SQL 不能为空")
            .MinimumLength(10).WithMessage("SQL 过短")
            .Must(BeReadOnlySql).WithMessage("模板 SQL 仅允许 SELECT / WITH 查询语句");
    }

    private static bool BeReadOnlySql(string sql)
    {
        if (string.IsNullOrWhiteSpace(sql)) return false;
        var s = sql.TrimStart();
        return s.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase)
            || s.StartsWith("WITH", StringComparison.OrdinalIgnoreCase);
    }
}

public class PreviewSqlCommandValidator : AbstractValidator<PreviewSqlCommand>
{
    public PreviewSqlCommandValidator()
    {
        RuleFor(x => x.DataSourceId).GreaterThan(0).WithMessage("请选择数据源");
        RuleFor(x => x.Sql).NotEmpty().WithMessage("SQL 不能为空");
        RuleFor(x => x.MaxRows).InclusiveBetween(1, 5000).WithMessage("预览行数须在 1~5000 之间");
    }
}

// ============ Report ============

public class ExecuteReportCommandValidator : AbstractValidator<DynamicReport.Application.Commands.Report.ExecuteReportCommand>
{
    public ExecuteReportCommandValidator()
    {
        RuleFor(x => x)
            .Must(x => x.TemplateId.HasValue || !string.IsNullOrWhiteSpace(x.TemplateCode))
            .WithMessage("必须提供 templateId 或 templateCode");

        RuleFor(x => x.PageIndex).GreaterThan(0).WithMessage("页码必须大于 0");
        RuleFor(x => x.PageSize).GreaterThanOrEqualTo(0).WithMessage("每页条数不能为负");

        RuleFor(x => x.OutputFormat)
            .Must(f => new[] { "json", "excel", "csv" }.Contains(f.ToLowerInvariant()))
            .WithMessage("输出格式仅支持 Json / Excel / Csv");
    }
}

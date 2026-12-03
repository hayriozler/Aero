using Aero.Flight.Application.Interfaces;
using Aero.Flight.Contracts.Rules;
using Aero.Flight.Domain.Rules;
using Aero.Shared.Application;
using Microsoft.EntityFrameworkCore;

namespace Aero.Flight.Application.Rules;

public sealed record GetRulesQuery;

public sealed record GetRuleQuery(int Id);

public sealed class GetRulesQueryHandler(IFlightDbContext db)
    : IQueryHandler<GetRulesQuery, IReadOnlyList<RuleResponse>>
{
    public async Task<IReadOnlyList<RuleResponse>> HandleAsync(GetRulesQuery query, CancellationToken ct)
    {
        var rules = await db.Query<Rule>()
            .Include(r => r.Triggers)
            .Include(r => r.ConditionGroups).ThenInclude(g => g.Conditions)
            .Include(r => r.Actions)
            .OrderBy(r => r.Id)
            .ToListAsync(ct);

        return [.. rules.Select(RuleMapper.ToResponse)];
    }
}

public sealed class GetRuleQueryHandler(IFlightDbContext db)
    : IQueryHandler<GetRuleQuery, RuleResponse?>
{
    public async Task<RuleResponse?> HandleAsync(GetRuleQuery query, CancellationToken ct)
    {
        var rule = await db.Query<Rule>()
            .Include(r => r.Triggers)
            .Include(r => r.ConditionGroups).ThenInclude(g => g.Conditions)
            .Include(r => r.Actions)
            .FirstOrDefaultAsync(r => r.Id == query.Id, ct);

        return rule is null ? null : RuleMapper.ToResponse(rule);
    }
}

using System.Collections.Generic;
using System.Linq;
using starsky.foundation.platform.Tenancy;

namespace starskytest.FakeMocks;

public sealed class FakeTenantRegistry(params string[] activeTenants) : ITenantRegistry
{
	private readonly Dictionary<string, TenantRoots> _roots = new();

	private readonly List<string> _activeTenants = activeTenants.ToList();

	public IReadOnlyCollection<string> GetActiveTenantIds()
	{
		return _activeTenants;
	}

	public bool IsActive(string tenantId)
	{
		return _activeTenants.Contains(tenantId);
	}

	public TenantRoots? GetRoots(string tenantId)
	{
		return _roots.GetValueOrDefault(tenantId);
	}

	public void Invalidate()
	{
		// nothing to reload
	}

	public FakeTenantRegistry WithRoots(string tenantId, TenantRoots roots)
	{
		_roots[tenantId] = roots;
		return this;
	}
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.database.Data;
using starsky.foundation.database.Import;
using starsky.foundation.database.Models;
using starsky.foundation.database.Query;
using starsky.foundation.platform.Interfaces;
using starskytest.FakeMocks;

namespace starskytest.starsky.foundation.database.Import;

[TestClass]
public sealed class ImportQueryTest
{
	private readonly ApplicationDbContext _dbContext;
	private readonly ImportQuery _importQuery;
	private readonly IServiceScopeFactory _serviceScope;

	public ImportQueryTest()
	{
		_serviceScope = CreateNewScope();
		var scope = _serviceScope.CreateScope();
		_dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

		_importQuery = new ImportQuery(_serviceScope, new FakeConsoleWrapper(),
			new FakeIWebLogger(), _dbContext);
	}

	public TestContext TestContext { get; set; }

	private static IServiceScopeFactory CreateNewScope(string? name = null)
	{
		name ??= nameof(ImportQueryTest);
		var services = new ServiceCollection();
		services.AddDbContext<ApplicationDbContext>(options =>
			options.UseInMemoryDatabase(name));
		services.AddSingleton<IConsole, FakeConsoleWrapper>();
		var serviceProvider = services.BuildServiceProvider();
		return serviceProvider.GetRequiredService<IServiceScopeFactory>();
	}

	[TestMethod]
	public void TestConnection_True()
	{
		var result = _importQuery.TestConnection();
		Assert.IsTrue(result);
	}

	[TestMethod]
	public void TestConnection_Null()
	{
		var result = new ImportQuery(null, new FakeConsoleWrapper(), new FakeIWebLogger())
			.TestConnection();
		Assert.IsFalse(result);
	}

	[TestMethod]
	public async Task IsHashInImportDbAsync_True()
	{
		var injectServiceScope = new InjectServiceScope(_serviceScope);
		await injectServiceScope.ExecuteAsync(async dbContext =>
		{
			await dbContext.ImportIndex.AddAsync(
				new ImportIndexItem
				{
					Status = ImportStatus.Ok,
					FileHash = "TEST2",
					AddToDatabase = DateTime.UtcNow
				}, TestContext.CancellationTokenSource.Token);
			await dbContext.SaveChangesAsync(TestContext.CancellationTokenSource.Token);
			return true;
		});

		var result = await _importQuery.IsHashInImportDbAsync("TEST2");
		Assert.IsTrue(result);
	}

	[TestMethod]
	public async Task IsHashInImportDbAsync_NotFound()
	{
		_dbContext.ImportIndex.Add(new ImportIndexItem
		{
			Status = ImportStatus.Ok,
			FileHash = "TEST",
			AddToDatabase = DateTime.UtcNow
		});

		var result = await _importQuery.IsHashInImportDbAsync("Not-found");
		Assert.IsFalse(result);
	}

	[TestMethod]
	public async Task IsHashInImportDbAsync_ContextFail()
	{
		var result = await new ImportQuery(null,
			new FakeConsoleWrapper(), new FakeIWebLogger()).IsHashInImportDbAsync("TEST");
		Assert.IsFalse(result);
	}

	[TestMethod]
	public async Task AddAsync()
	{
		var expectedResult = new ImportIndexItem { FileHash = "TEST3" };
		var serviceScopeFactory = CreateNewScope();
		var scope = serviceScopeFactory.CreateScope();
		var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

		await new ImportQuery(serviceScopeFactory, new FakeConsoleWrapper(),
			new FakeIWebLogger()).AddAsync(expectedResult);

		var queryFromDb =
			await dbContext.ImportIndex.FirstOrDefaultAsync(p =>
				p.FileHash == expectedResult.FileHash, TestContext.CancellationTokenSource.Token);

		Assert.AreEqual(expectedResult.FileHash, queryFromDb?.FileHash);
	}

	[TestMethod]
	public async Task History()
	{
		var expectedResult = new ImportIndexItem
		{
			AddToDatabase = DateTime.UtcNow,
			FileHash = "TEST8"
		};
		var serviceScopeFactory = CreateNewScope();

		await new ImportQuery(serviceScopeFactory, new FakeConsoleWrapper(),
			new FakeIWebLogger()).AddAsync(expectedResult);

		var historyResult = new ImportQuery(serviceScopeFactory,
			new FakeConsoleWrapper(), new FakeIWebLogger()).History();

		if ( historyResult.Count == 0 )
		{
			throw new WebException("should not be 0");
		}

		Assert.IsTrue(historyResult.Exists(p => p.FileHash == "TEST8"));
	}

	[TestMethod]
	public async Task GetAll_WithScopeFactory_ReturnsItems()
	{
		var expectedResult =
			new ImportIndexItem { AddToDatabase = DateTime.UtcNow, FileHash = "GETALL1" };
		var serviceScopeFactory = CreateNewScope(nameof(GetAll_WithScopeFactory_ReturnsItems));

		await new ImportQuery(serviceScopeFactory, new FakeConsoleWrapper(),
			new FakeIWebLogger()).AddAsync(expectedResult);

		var result = new ImportQuery(serviceScopeFactory,
			new FakeConsoleWrapper(), new FakeIWebLogger()).GetAll();

		Assert.IsTrue(result.Exists(p => p.FileHash == "GETALL1"));
	}

	[TestMethod]
	public void GetAll_WithoutScopeFactory_UsesDbContext()
	{
		var options = new DbContextOptionsBuilder<ApplicationDbContext>()
			.UseInMemoryDatabase(nameof(GetAll_WithoutScopeFactory_UsesDbContext))
			.Options;
		using var dbContext = new ApplicationDbContext(options);
		dbContext.ImportIndex.Add(new ImportIndexItem
		{
			AddToDatabase = DateTime.UtcNow,
			FileHash = "GETALL2"
		});
		dbContext.SaveChanges();

		var result =
			new ImportQuery(null, new FakeConsoleWrapper(), new FakeIWebLogger(), dbContext)
				.GetAll();

		Assert.IsTrue(result.Exists(p => p.FileHash == "GETALL2"));
	}

	[TestMethod]
	public async Task AddRangeAsync()
	{
		var expectedResult = new List<ImportIndexItem>
		{
			new() { FileHash = "TEST4" }, new() { FileHash = "TEST5" }
		};
		var serviceScopeFactory = CreateNewScope();
		var scope = serviceScopeFactory.CreateScope();
		var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

		await new ImportQuery(serviceScopeFactory, new FakeConsoleWrapper(),
			new FakeIWebLogger()).AddRangeAsync(expectedResult);

		var queryFromDb = await dbContext.ImportIndex
			.Where(p => p.FileHash == "TEST4" || p.FileHash == "TEST5")
			.ToListAsync(TestContext.CancellationTokenSource.Token);
		Assert.AreEqual(expectedResult.FirstOrDefault()?.FileHash,
			queryFromDb.FirstOrDefault()?.FileHash);
		Assert.AreEqual(expectedResult[1].FileHash, queryFromDb[1].FileHash);
	}

	[TestMethod]
	public void AddRange()
	{
		var expectedResult = new List<ImportIndexItem>
		{
			new() { FileHash = "TEST4" }, new() { FileHash = "TEST5" }
		};
		var serviceScopeFactory = CreateNewScope();
		var scope = serviceScopeFactory.CreateScope();
		var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

		new ImportQuery(serviceScopeFactory, new FakeConsoleWrapper(), new FakeIWebLogger())
			.AddRange(expectedResult);

		var queryFromDb = dbContext
			.ImportIndex.Where(p => p.FileHash == "TEST4" || p.FileHash == "TEST5").ToList();
		Assert.AreEqual(expectedResult.FirstOrDefault()!.FileHash,
			queryFromDb.FirstOrDefault()!.FileHash);
		Assert.AreEqual(expectedResult[1].FileHash, queryFromDb[1].FileHash);
	}

	[TestMethod]
	public async Task RemoveItemAsync_RemovesItemFromImportIndex()
	{
		// Arrange
		var importIndexItem = new ImportIndexItem { Id = 1825 };

		// Set up a temporary in-memory database for testing
		var serviceProvider = new ServiceCollection()
			.AddDbContext<ApplicationDbContext>(options =>
				options.UseInMemoryDatabase("TestDatabase123456789"))
			.BuildServiceProvider();

		using ( var scope = serviceProvider.CreateScope() )
		{
			var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

			// Add the importIndexItem to the import index
			dbContext.ImportIndex.Add(importIndexItem);
			await dbContext.SaveChangesAsync(TestContext.CancellationTokenSource.Token);
		}

		var scopeFactory = serviceProvider.GetRequiredService<IServiceScopeFactory>();
		var console = new FakeConsoleWrapper();
		var logger = new FakeIWebLogger();
		using ( var scope = serviceProvider.CreateScope() )
		{
			var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
			var importQuery = new ImportQuery(scopeFactory, console, logger, dbContext);

			// Act
			await importQuery.RemoveItemAsync(importIndexItem);
		}

		// Assert
		using ( var scope = serviceProvider.CreateScope() )
		{
			var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

			// Ensure that the item is removed from the import index
			Assert.IsFalse(await dbContext.ImportIndex.AnyAsync(x => x.Id == importIndexItem.Id,
				TestContext.CancellationTokenSource.Token));
		}
	}

	[TestMethod]
	public async Task ImportQuery_RemoveAsync_Disposed()
	{
		var addedItems = new List<ImportIndexItem>
		{
			new() { FileHash = "RemoveAsync_Disposed__1" },
			new() { FileHash = "RemoveAsync_Disposed__2" }
		};

		var serviceScopeFactory = CreateNewScope();
		var scope = serviceScopeFactory.CreateScope();
		var dbContextDisposed = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

		await dbContextDisposed.ImportIndex.AddRangeAsync(addedItems,
			TestContext.CancellationTokenSource.Token);
		await dbContextDisposed.SaveChangesAsync(TestContext.CancellationTokenSource.Token);

		// Dispose here
		await dbContextDisposed.DisposeAsync();

		var importQuery = new ImportQuery(serviceScopeFactory, new FakeConsoleWrapper(),
			new FakeIWebLogger(), dbContextDisposed);

		await importQuery.RemoveItemAsync(addedItems[0]);
		await importQuery.RemoveItemAsync(addedItems[1]);

		var injectServiceScope = new InjectServiceScope(serviceScopeFactory);
		var queryFromDb = await injectServiceScope.ExecuteAsync(async context =>
			await context.FileIndex.Where(p =>
				p.FileHash == addedItems[0].FilePath || p.FileHash == addedItems[1].FilePath
			).ToListAsync(TestContext.CancellationTokenSource.Token));

		Assert.IsEmpty(queryFromDb);
	}

	[TestMethod]
	public async Task RemoveItemAsync_ShouldDetachEntity()
	{
		// Arrange
		var importIndexItem = new ImportIndexItem { Id = 1020, FileHash = "testhash" };
		_dbContext.ImportIndex.Add(importIndexItem);
		// Attach something to the local cache
		_dbContext.Set<ImportIndexItem>()
			.Local.Add(importIndexItem);
		await _dbContext.SaveChangesAsync(TestContext.CancellationTokenSource.Token);

		// Act
		await _importQuery.RemoveItemAsync(importIndexItem);

		// Assert
		var local =
			_dbContext.ImportIndex.Local.FirstOrDefault(entry => entry.Id == importIndexItem.Id);
		Assert.IsNull(local);
	}

	[TestMethod]
	public async Task RemoveItemAsync_DbUpdateConcurrencyException()
	{
		var addedItems = new List<ImportIndexItem>
		{
			new() { FileHash = "RemoveAsync_Disposed__3" }
		};

		var serviceScopeFactory =
			CreateNewScope(nameof(RemoveItemAsync_DbUpdateConcurrencyException));
		var options = new DbContextOptionsBuilder<ApplicationDbContext>()
			.UseInMemoryDatabase(nameof(RemoveItemAsync_DbUpdateConcurrencyException))
			.Options;
		var dbContext = new ConcurrencyExceptionApplicationDbContext(options);

		var webLogger = new FakeIWebLogger();
		var importQuery = new ImportQuery(serviceScopeFactory, new FakeConsoleWrapper(),
			webLogger, dbContext);

		await importQuery.RemoveItemAsync(addedItems[0], 1);

		Assert.HasCount(2, webLogger.TrackedInformation);
		Assert.IsTrue(webLogger.TrackedInformation[0].Item2?.StartsWith(
			"Import [RemoveItemAsync] catch-ed " +
			"DbUpdateConcurrencyException (retry)"));
		Assert.IsTrue(webLogger.TrackedInformation[1].Item2?.StartsWith(
			"Import [RemoveItemAsync] catch-ed " +
			"AggregateException (ignored after retry)"));
	}

	[TestMethod]
	public async Task RemoveItemAsync_SqliteExceptionApplicationDbContext()
	{
		var addedItems = new List<ImportIndexItem>
		{
			new() { FileHash = "RemoveAsync_Disposed__4" }
		};

		var serviceScopeFactory =
			CreateNewScope(nameof(RemoveItemAsync_SqliteExceptionApplicationDbContext));
		var options = new DbContextOptionsBuilder<ApplicationDbContext>()
			.UseInMemoryDatabase(nameof(RemoveItemAsync_SqliteExceptionApplicationDbContext))
			.Options;
		var dbContext = new SqliteExceptionApplicationDbContext(options);

		var webLogger = new FakeIWebLogger();
		var importQuery = new ImportQuery(serviceScopeFactory, new FakeConsoleWrapper(),
			webLogger, dbContext);

		await importQuery.RemoveItemAsync(addedItems[0], 1);

		Assert.HasCount(1, webLogger.TrackedInformation);
		Assert.IsTrue(webLogger.TrackedInformation[0].Item2?.StartsWith(
			"Import [RemoveItemAsync] catch-ed " +
			"AggregateException (ignored after retry)"));
	}

	[TestMethod]
	public async Task RemoveItemAsync_InValidOperationExceptionApplicationDbContext()
	{
		var addedItems = new List<ImportIndexItem>
		{
			new() { FileHash = "RemoveAsync_InValidOperationException" }
		};

		var serviceScopeFactory =
			CreateNewScope(nameof(RemoveItemAsync_InValidOperationExceptionApplicationDbContext));
		var options = new DbContextOptionsBuilder<ApplicationDbContext>()
			.UseInMemoryDatabase(
				nameof(RemoveItemAsync_InValidOperationExceptionApplicationDbContext))
			.Options;
		var dbContext = new InValidOperationExceptionApplicationDbContext(options);

		var webLogger = new FakeIWebLogger();
		var importQuery = new ImportQuery(serviceScopeFactory, new FakeConsoleWrapper(),
			webLogger, dbContext);

		await importQuery.RemoveItemAsync(addedItems[0], 1);

		Assert.HasCount(1, webLogger.TrackedInformation);
		Assert.IsTrue(webLogger.TrackedInformation[0].Item2?.StartsWith(
			"Import [RemoveItemAsync] catch-ed " +
			"AggregateException (ignored after retry)"));
	}

	private sealed class ConcurrencyExceptionApplicationDbContext : ApplicationDbContext
	{
		public ConcurrencyExceptionApplicationDbContext(DbContextOptions options) : base(options)
		{
		}

		public override DbSet<FileIndexItem> FileIndex
		{
			get => throw new DbUpdateConcurrencyException();
			set
			{
				// do nothing
			}
		}

		public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
		{
			throw new DbUpdateConcurrencyException();
		}
	}

	private sealed class InValidOperationExceptionApplicationDbContext : ApplicationDbContext
	{
		public InValidOperationExceptionApplicationDbContext(DbContextOptions options) : base(
			options)
		{
		}

		public override DbSet<FileIndexItem> FileIndex
		{
			get => throw new InvalidOperationException();
			set
			{
				// do nothing
			}
		}

		public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
		{
			throw new InvalidOperationException();
		}
	}

	private sealed class SqliteExceptionApplicationDbContext : ApplicationDbContext
	{
		public SqliteExceptionApplicationDbContext(DbContextOptions options) : base(options)
		{
		}

		public override DbSet<FileIndexItem> FileIndex
		{
			get => throw new SqliteException("Database is locked", 1);
			set
			{
				// do nothing
			}
		}

		public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
		{
			throw new SqliteException("Database is locked", 1);
		}
	}
}

[TestClass]
public sealed class ImportQuery_ScopeFactoryNull_Tests
{
	public required TestContext TestContext { get; set; }

	private static ApplicationDbContext CreateInMemoryContext(string name)
	{
		var builder = new DbContextOptionsBuilder<ApplicationDbContext>();
		builder.UseInMemoryDatabase(name);
		return new ApplicationDbContext(builder.Options);
	}


	[TestMethod]
	public void TestConnection_UsesProvidedDbContext_WhenScopeFactoryNull()
	{
		var ctx = CreateInMemoryContext(
			nameof(TestConnection_UsesProvidedDbContext_WhenScopeFactoryNull));
		var console = new FakeConsoleWrapper();
		var logger = new FakeIWebLogger();

		var sut = new ImportQuery(null, console, logger, ctx);

		var result = sut.TestConnection();

		Assert.IsTrue(result);
	}

	[TestMethod]
	public async Task IsHashInImportDbAsync_ReturnsTrue_WhenHashExists_WithScopeFactoryNull()
	{
		var ctx = CreateInMemoryContext(
			nameof(IsHashInImportDbAsync_ReturnsTrue_WhenHashExists_WithScopeFactoryNull));
		var console = new FakeConsoleWrapper();
		var logger = new FakeIWebLogger();

		var item = new ImportIndexItem { FileHash = "h1", AddToDatabase = DateTime.UtcNow };
		await ctx.ImportIndex.AddAsync(item, TestContext.CancellationToken);
		await ctx.SaveChangesAsync(TestContext.CancellationToken);

		var sut = new ImportQuery(null, console, logger, ctx);

		var result = await sut.IsHashInImportDbAsync("h1");

		Assert.IsTrue(result);
	}

	[TestMethod]
	public async Task AddAsync_AddsItem_WhenScopeFactoryNull()
	{
		var ctx = CreateInMemoryContext(
			nameof(AddAsync_AddsItem_WhenScopeFactoryNull));
		var console = new FakeConsoleWrapper();
		var logger = new FakeIWebLogger();

		var sut = new ImportQuery(null, console, logger, ctx);

		var item = new ImportIndexItem { FileHash = "h_add", AddToDatabase = DateTime.UtcNow };
		var result = await sut.AddAsync(item);

		Assert.IsTrue(result);
		var saved = await ctx.ImportIndex.FirstOrDefaultAsync(p => p.FileHash == "h_add",
			TestContext.CancellationToken);
		Assert.IsNotNull(saved);
		Assert.IsNotEmpty(console.WrittenLines);
	}

	[TestMethod]
	public void History_ReturnsRecentItems_WhenScopeFactoryNull()
	{
		var ctx = CreateInMemoryContext(nameof(History_ReturnsRecentItems_WhenScopeFactoryNull));
		var console = new FakeConsoleWrapper();
		var logger = new FakeIWebLogger();

		ctx.ImportIndex.Add(new ImportIndexItem
		{
			FileHash = "h_old",
			AddToDatabase = DateTime.UtcNow.AddDays(-3)
		});
		ctx.ImportIndex.Add(new ImportIndexItem
		{
			FileHash = "h_new",
			AddToDatabase = DateTime.UtcNow
		});
		ctx.SaveChanges();

		var sut = new ImportQuery(null, console, logger, ctx);

		var result = sut.History();

		Assert.IsNotNull(result);
		Assert.IsTrue(result.All(p => p.AddToDatabase >= DateTime.UtcNow.AddDays(-1)));
		Assert.Contains(p => p.FileHash == "h_new", result);
	}

	[TestMethod]
	public async Task AddRangeAsync_AddsItems_WhenScopeFactoryNull()
	{
		var ctx = CreateInMemoryContext(nameof(AddRangeAsync_AddsItems_WhenScopeFactoryNull));
		var console = new FakeConsoleWrapper();
		var logger = new FakeIWebLogger();

		var sut = new ImportQuery(null, console, logger, ctx);

		var list = new List<ImportIndexItem>
		{
			new() { FileHash = "r1", AddToDatabase = DateTime.UtcNow },
			new() { FileHash = "r2", AddToDatabase = DateTime.UtcNow }
		};

		var result = await sut.AddRangeAsync(list);

		Assert.IsNotNull(result);
		Assert.HasCount(2, result);
		Assert.AreEqual(2, await ctx.ImportIndex.CountAsync(TestContext.CancellationToken));
		Assert.IsNotEmpty(console.WrittenLines);
	}

	[TestMethod]
	public async Task RemoveItemAsync_RemovesItem_WhenScopeFactoryNull()
	{
		var ctx = CreateInMemoryContext(nameof(RemoveItemAsync_RemovesItem_WhenScopeFactoryNull));
		var console = new FakeConsoleWrapper();
		var logger = new FakeIWebLogger();

		var item = new ImportIndexItem { FileHash = "to_remove", AddToDatabase = DateTime.UtcNow };
		await ctx.ImportIndex.AddAsync(item, TestContext.CancellationToken);
		await ctx.SaveChangesAsync(TestContext.CancellationToken);

		var sut = new ImportQuery(null, console, logger, ctx);

		var removed = await sut.RemoveItemAsync(item);

		Assert.IsNotNull(removed);
		Assert.IsNull(await ctx.ImportIndex.FirstOrDefaultAsync(
			p => p.FileHash == "to_remove",
			TestContext.CancellationToken));
	}

	[TestMethod]
	public void AddRange_Sync_AddsItems_WhenScopeFactoryNull()
	{
		var ctx = CreateInMemoryContext(nameof(AddRange_Sync_AddsItems_WhenScopeFactoryNull));
		var console = new FakeConsoleWrapper();
		var logger = new FakeIWebLogger();

		var sut = new ImportQuery(null, console, logger, ctx);

		var list = new List<ImportIndexItem>
		{
			new() { FileHash = "s1", AddToDatabase = DateTime.UtcNow },
			new() { FileHash = "s2", AddToDatabase = DateTime.UtcNow }
		};

		var result = sut.AddRange(list);

		Assert.IsNotNull(result);
		Assert.AreEqual(2, ctx.ImportIndex.Count());
		Assert.IsNotEmpty(console.WrittenLines);
	}
}

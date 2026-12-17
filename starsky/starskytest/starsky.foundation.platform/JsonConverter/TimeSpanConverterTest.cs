using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace starskytest.starsky.foundation.platform.JsonConverter;

/// <summary>
///     @see: https://github.com/Macross-Software/core/blob/9da46ac4aff13a16c639f9a354214798cfc3a38b/
///     ClassLibraries/Macross.Json.Extensions/Test/JsonTimeSpanConverterTests.cs
/// </summary>
[TestClass]
[SuppressMessage("Performance", "CA1869:Cache and reuse \'JsonSerializerOptions\' instances")]
public sealed class JsonTimeSpanConverterTests
{
	[TestMethod]
	[DataRow(typeof(TimeSpan), true)]
	[DataRow(typeof(TimeSpan?), true)]
	[DataRow(typeof(int?), false)]
	[DataRow(typeof(string), false)]
	public void CanConvert_ReturnsExpected(Type typeToConvert, bool expected)
	{
		var factory = new JsonTimeSpanConverter();

		Assert.AreEqual(expected, factory.CanConvert(typeToConvert));
	}

	[TestMethod]
	public void TimeSpanSerializationTest()
	{
		var json = JsonSerializer.Serialize(
			new TestClass { TimeSpan = new TimeSpan(1, 2, 3) });

		Assert.AreEqual(@"{""TimeSpan"":""01:02:03""}", json);
	}

	[TestMethod]
	public void NullableTimeSpanSerializationTest()
	{
		var json = JsonSerializer.Serialize(
			new NullableTestClass { TimeSpan = new TimeSpan(1, 2, 3) });

		Assert.AreEqual(@"{""TimeSpan"":""01:02:03""}", json);

		json = JsonSerializer.Serialize(new NullableTestClass());

		Assert.AreEqual(@"{""TimeSpan"":null}", json);
	}

	[TestMethod]
	[DataRow(null, @"null")]
	[DataRow(0, @"""00:00:00""")]
	public void NullableTimeSpanWriteTest(object? value, string expectedJson)
	{
		var options = new JsonSerializerOptions();
		var converter =
			( JsonConverter<TimeSpan?> ) new JsonTimeSpanConverter().CreateConverter(
				typeof(TimeSpan?),
				options);

		TimeSpan? timeSpan = value is null ? null : new TimeSpan(( int ) value, 0, 0);

		using var stream = new MemoryStream();
		using var writer = new Utf8JsonWriter(stream);

		converter.Write(writer, timeSpan, options);
		writer.Flush();

		Assert.AreEqual(expectedJson, Encoding.UTF8.GetString(stream.ToArray()));
	}

	[TestMethod]
	public void TimeSpanSerializationUsingOptionsTest()
	{
		var options = new JsonSerializerOptions();
		options.Converters.Add(new JsonTimeSpanConverter());

		// instead of JsonConvert.SerializeObject
		var json = JsonSerializer.Serialize(new TimeSpan(1, 2, 3), options);

		Assert.AreEqual(@"""01:02:03""", json);

		TimeSpan? nullableTimeSpan = null;

		// ReSharper disable once ExpressionIsAlwaysNull
		json = JsonSerializer.Serialize(nullableTimeSpan, options);

		Assert.AreEqual(@"null", json);
	}

	[TestMethod]
	public void TimeSpanDeserializationTest()
	{
		var actual = JsonSerializer.Deserialize<TestClass>(@"{""TimeSpan"":""01:02:03""}");

		Assert.IsNotNull(actual);
		Assert.AreEqual(new TimeSpan(1, 2, 3), actual.TimeSpan);
	}

	[TestMethod]
	public void TimeSpanInvalidDeserializationTest()
	{
		// Arrange
		const string json = @"{""TimeSpan"":null}";

		// Act & Assert
		Assert.ThrowsExactly<JsonException>(() => { JsonSerializer.Deserialize<TestClass>(json); });
	}

	[TestMethod]
	public void NullableTimeSpanDeserializationTest()
	{
		var actual = JsonSerializer.Deserialize<
			NullableTestClass?>(@"{""TimeSpan"":""01:02:03""}");

		Assert.IsNotNull(actual);
		Assert.IsTrue(actual.TimeSpan.HasValue);
		Assert.AreEqual(new TimeSpan(1, 2, 3), actual.TimeSpan);

		actual = JsonSerializer.Deserialize<NullableTestClass>(@"{""TimeSpan"":null}");

		Assert.IsNotNull(actual);
		Assert.IsFalse(actual.TimeSpan.HasValue);
	}

	[TestMethod]
	public void TimeSpanDeserializationUsingOptionsTest()
	{
		var options = new JsonSerializerOptions();
		options.Converters.Add(new JsonTimeSpanConverter());

		TimeSpan? actual = JsonSerializer.Deserialize<TimeSpan>(@"""01:02:03""", options);

		Assert.IsTrue(actual.HasValue);
		Assert.AreEqual(new TimeSpan(1, 2, 3), actual);

		actual = JsonSerializer.Deserialize<TimeSpan?>(@"null", options);

		Assert.IsFalse(actual.HasValue);
	}

	[TestMethod]
	public void NullableTimeSpanInvalidDeserializationTest()
	{
		// Act & Assert
		var exception = Assert.ThrowsExactly<JsonException>(() =>
		{
			JsonSerializer.Deserialize<NullableTestClass>(@"{""TimeSpan"":1}");
		});

		// Additional assertions (optional)
		Assert.IsNotNull(exception);
	}

	[TestMethod]
	public void TimeSpanInvalidDeserializationUsingOptionsTest()
	{
		// Arrange
		var options = new JsonSerializerOptions();
		options.Converters.Add(new JsonTimeSpanConverter());

		// Act & Assert
		Assert.ThrowsExactly<JsonException>(() =>
		{
			JsonSerializer.Deserialize<TimeSpan>(@"null", options);
		});
	}

	private sealed class TestClass
	{
		[JsonConverter(typeof(JsonTimeSpanConverter))]
		public TimeSpan TimeSpan { get; set; }
	}

	private sealed class NullableTestClass
	{
		[JsonConverter(typeof(JsonTimeSpanConverter))]
		public TimeSpan? TimeSpan { get; set; }
	}
}

using SharpToon.Linq;
using SharpToon.Serialization;

namespace SharpToon.Tests;

/// <summary>Keeps the samples in README.md honest.</summary>
public class ReadmeSampleTests
{
    public readonly record struct SensorReading(int Id, string Sensor, double Celsius, bool Faulty);

    private static List<SensorReading> CreateReadings()
    {
        var random = new Random(42);
        string[] sensors = ["intake", "exhaust", "ambient"];

        return
        [
            .. Enumerable.Range(1, 4).Select(i => new SensorReading(
                Id: i,
                Sensor: sensors[random.Next(sensors.Length)],
                Celsius: Math.Round(random.NextDouble() * 100, 2),
                Faulty: random.Next(5) == 0)),
        ];
    }

    [Fact]
    public void Random_struct_list_round_trips()
    {
        List<SensorReading> readings = CreateReadings();

        string toon = ToonConvert.SerializeObject(readings);
        List<SensorReading>? clone = ToonConvert.DeserializeObject<List<SensorReading>>(toon);

        Assert.Equal(readings, clone);
        Assert.Equal(
            "[4]{Id,Sensor,Celsius,Faulty}:\n" +
            "  1,ambient,14.09,true\n" +
            "  2,exhaust,16.84,false\n" +
            "  3,ambient,51.29,true\n" +
            "  4,ambient,23.46,false",
            toon);
    }

    [Fact]
    public void Random_struct_list_collapses_to_one_header_line()
    {
        ToonValue document = ToonConvert.Parse(ToonConvert.SerializeObject(CreateReadings()));

        Assert.Equal(4, Assert.IsType<ToonArray>(document).Count);
    }

    [Fact]
    public void Random_struct_list_honours_delimiter_and_naming_settings()
    {
        var settings = new ToonSerializerSettings
        {
            Delimiter = ToonDelimiter.Pipe,
            ContractResolver = new DefaultToonContractResolver { NamingStrategy = ToonNamingStrategy.SnakeCase },
        };

        string toon = ToonConvert.SerializeObject(CreateReadings(), settings);

        Assert.Equal(
            "[4|]{id|sensor|celsius|faulty}:\n" +
            "  1|ambient|14.09|true\n" +
            "  2|exhaust|16.84|false\n" +
            "  3|ambient|51.29|true\n" +
            "  4|ambient|23.46|false",
            toon);
    }
}

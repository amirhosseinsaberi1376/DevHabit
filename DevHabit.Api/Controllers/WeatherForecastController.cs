using Microsoft.AspNetCore.Mvc;
using System.Security.Cryptography;

namespace DevHabit.Api.Controllers;
    [ApiController]
    [Route("[controller]")]
#pragma warning disable CA1515 // Consider making public types internal
public class WeatherForecastController : ControllerBase
#pragma warning restore CA1515 // Consider making public types internal
{
        private static readonly string[] Summaries =
        [
            "Freezing", "Bracing", "Chilly", "Cool", "Mild", "Warm", "Balmy", "Hot", "Sweltering", "Scorching"
        ];

        [HttpGet(Name = "GetWeatherForecast")]
        public IEnumerable<WeatherForecast> Get()
        {
            return Enumerable.Range(1, 5).Select(index => new WeatherForecast
            {
                Date = DateOnly.FromDateTime(DateTime.Now.AddDays(index)),
                TemperatureC = RandomNumberGenerator.GetInt32(-20, 55),
                Summary = Summaries[RandomNumberGenerator.GetInt32(Summaries.Length)]
            })
            .ToArray();
        }
    }


using BookingManagement.Service.Models;
using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace BookingManagement.Service.Tools;

public sealed class BookingSchemaExamplesFilter : ISchemaFilter
{
    public void Apply(OpenApiSchema schema, SchemaFilterContext context)
    {
        if (context.Type == typeof(CreateBookingRequest))
        {
            schema.Example = new OpenApiObject
            {
                ["resourceId"] = new OpenApiString("4282-R1"),
                ["customerName"] = new OpenApiString("Omar"),
                ["seats"] = new OpenApiInteger(2)
            };
        }
        else if (context.Type == typeof(UpdateBookingRequest))
        {
            schema.Example = new OpenApiObject
            {
                ["customerName"] = new OpenApiString("Omar"),
                ["seats"] = new OpenApiInteger(3)
            };
        }
        else if (context.Type == typeof(BookingResponse))
        {
            schema.Example = new OpenApiObject
            {
                ["bookingId"] = new OpenApiString("TXN-1A2B3C4D"),
                ["reservationId"] = new OpenApiString("RES-1234567890"),
                ["resourceId"] = new OpenApiString("4282-R1"),
                ["customerName"] = new OpenApiString("Omar"),
                ["seats"] = new OpenApiInteger(2),
                ["status"] = new OpenApiString("CONFIRMED"),
                ["remainingCapacity"] = new OpenApiInteger(4300),
                ["createdAtUtc"] = new OpenApiString("2026-12-15T20:00:00Z"),
                ["updatedAtUtc"] = new OpenApiString("2026-12-15T20:00:00Z")
            };
        }
    }
}


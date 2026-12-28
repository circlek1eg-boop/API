using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Data.SqlClient;
using System.Text;

[ApiController]
[Route("api/[controller]")]
public class ItemsController : ControllerBase
{
    private readonly string _connStr;
    private readonly string _connStr71;
    private readonly string _apiKey;
    private readonly string _apiKeyItemCard;
    
    public ItemsController(IConfiguration configuration)
    {
        _connStr = configuration.GetConnectionString("DefaultConnection");
        _connStr71 = configuration.GetConnectionString("DefaultConnection71");
        _apiKey = configuration["ApiSettings:ApiKey"];
        _apiKeyItemCard = configuration["ApiSettings:ApiKeyItemCard"];
    }

    [HttpGet("ItemCard")]
    public async Task<IActionResult> ItemCard(
        [FromHeader(Name = "x-api-key")] string apiKey,
        string? items = null,
        string? categories = null)
    {
        if (string.IsNullOrWhiteSpace(apiKey) || apiKey != _apiKeyItemCard)
        {
            return Unauthorized(new
            {
                success = false,
                message = "Invalid API Key."
            });
        }

        try
        {
            using SqlConnection con = new SqlConnection(_connStr71);
            await con.OpenAsync();

            StringBuilder query = new StringBuilder(@"
            SELECT DISTINCT
                b.ProductNumber AS ItemNumber,
                b.ProductName AS ItemName,
                Bar.Barcode AS BarCode,
                s.Physicalinvent AS Qty,
                Invent.WAREHOUSENAME AS StoreName,
                It.Price AS Price
            FROM
            (
                SELECT
                    SUM(Physicalinvent) AS Physicalinvent,
                    ItemId,
                    InventLocationId
                FROM D365SyncDB.dbo.GP_InventSum
                WHERE dataAreaId = 'tmt'
                GROUP BY ItemId, InventLocationId
            ) s

            LEFT JOIN AllProducts b
                ON b.ProductNumber COLLATE SQL_Latin1_General_CP1_CI_AS = s.ItemId

            LEFT JOIN
            (
                SELECT DISTINCT
                    ItemRelation AS ItemId,
                    Amount AS Price
                FROM D365SyncDB.dbo.GP_PriceDiscTable
                WHERE dataAreaId = 'tmt'
            ) It
                ON b.ProductNumber = It.ItemId

            LEFT JOIN D365SyncDB.dbo.ProductBarcodeAssociations Bar
                ON Bar.ItemNumber = s.ItemId

            INNER JOIN D365SyncDB.dbo.Warehouses Invent
                ON Invent.WAREHOUSEID = s.InventLocationId

            WHERE 1 = 1
        ");

            using SqlCommand cmd = new SqlCommand
            {
                Connection = con
            };

            // Filter by Items (Barcode)
            if (!string.IsNullOrWhiteSpace(items))
            {
                var itemList = items
                    .Split(',', StringSplitOptions.RemoveEmptyEntries)
                    .Select(x => x.Trim())
                    .Where(x => x.Length > 0)
                    .Distinct()
                    .ToList();

                if (itemList.Any())
                {
                    List<string> parameters = new();

                    for (int i = 0; i < itemList.Count; i++)
                    {
                        string parameterName = $"@item{i}";
                        parameters.Add(parameterName);
                        cmd.Parameters.AddWithValue(parameterName, itemList[i]);
                    }

                    query.Append($" AND Bar.Barcode IN ({string.Join(",", parameters)})");
                }
            }

            // Filter by Categories (Product Name)
            if (!string.IsNullOrWhiteSpace(categories))
            {
                var categoryList = categories
                    .Split(',', StringSplitOptions.RemoveEmptyEntries)
                    .Select(x => x.Trim())
                    .Where(x => x.Length > 0)
                    .Distinct()
                    .ToList();

                if (categoryList.Any())
                {
                    List<string> parameters = new();

                    for (int i = 0; i < categoryList.Count; i++)
                    {
                        string parameterName = $"@cat{i}";
                        parameters.Add(parameterName);
                        cmd.Parameters.AddWithValue(parameterName, categoryList[i]);
                    }

                    query.Append($" AND b.ProductName IN ({string.Join(",", parameters)})");
                }
            }

            cmd.CommandText = query.ToString();

            List<object> data = new();

            using SqlDataReader reader = await cmd.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                data.Add(new
                {
                    ItemNumber = reader["ItemNumber"]?.ToString(),
                    ItemName = reader["ItemName"]?.ToString(),
                    BarCode = reader["BarCode"]?.ToString(),
                    Qty = reader["Qty"] == DBNull.Value ? 0 : Convert.ToDecimal(reader["Qty"]),
                    StoreName = reader["StoreName"]?.ToString(),
                    Price = reader["Price"] == DBNull.Value ? 0 : Convert.ToDecimal(reader["Price"])
                });
            }

            return Ok(new
            {
                success = true,
                count = data.Count,
                data
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new
            {
                success = false,
                message = ex.Message
            });
        }
    }
    [HttpGet("SearchItems")]
    public async Task<IActionResult> SearchItems(
        [FromHeader(Name = "x-api-key")] string apiKey,
        string? items = null,
        string? categories = null)
    {
        if (string.IsNullOrWhiteSpace(apiKey) || apiKey != _apiKey)
        {
            return Unauthorized(new
            {
                success = false,
                message = "Invalid API Key."
            });
        }

        try
        {
            using SqlConnection con = new SqlConnection(_connStr);
            await con.OpenAsync();

            StringBuilder query = new StringBuilder(@"
                SELECT DISTINCT
                    ItemLookupCode_Trim,
                    dpname
                FROM ItemsData
                WHERE 1 = 1
            ");

            SqlCommand cmd = new SqlCommand
            {
                Connection = con
            };

            // Filter by Items
            if (!string.IsNullOrWhiteSpace(items))
            {
                var itemList = items
                    .Split(',', StringSplitOptions.RemoveEmptyEntries)
                    .Select(x => x.Trim())
                    .Distinct()
                    .ToList();

                if (itemList.Any())
                {
                    List<string> parameters = new();

                    for (int i = 0; i < itemList.Count; i++)
                    {
                        string parameterName = $"@item{i}";
                        parameters.Add(parameterName);
                        cmd.Parameters.AddWithValue(parameterName, itemList[i]);
                    }

                    query.Append($" AND ItemLookupCode_Trim IN ({string.Join(",", parameters)})");
                }
            }

            // Filter by Categories
            if (!string.IsNullOrWhiteSpace(categories))
            {
                var categoryList = categories
                    .Split(',', StringSplitOptions.RemoveEmptyEntries)
                    .Select(x => x.Trim())
                    .Distinct()
                    .ToList();

                if (categoryList.Any())
                {
                    List<string> parameters = new();

                    for (int i = 0; i < categoryList.Count; i++)
                    {
                        string parameterName = $"@cat{i}";
                        parameters.Add(parameterName);
                        cmd.Parameters.AddWithValue(parameterName, categoryList[i]);
                    }

                    query.Append($" AND dpname IN ({string.Join(",", parameters)})");
                }
            }

            cmd.CommandText = query.ToString();

            List<object> data = new();

            using SqlDataReader reader = await cmd.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                data.Add(new
                {
                    ItemCode = reader["ItemLookupCode_Trim"]?.ToString(),
                    Category = reader["dpname"]?.ToString()
                });
            }

            return Ok(new
            {
                success = true,
                count = data.Count,
                data
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new
            {
                success = false,
                message = ex.Message
            });
        }
    }
    [HttpGet("GetItems")]
    public async Task<IActionResult> GetItems(
        [FromHeader(Name = "x-api-key")] string apiKey,
        string? items = null,
        string? categories = null)
    {
        if (string.IsNullOrWhiteSpace(apiKey) || apiKey != _apiKey)
        {
            return Unauthorized(new
            {
                success = false,
                message = "Invalid API Key."
            });
        }

        try
        {
            using SqlConnection con = new SqlConnection(_connStr);
            await con.OpenAsync();

            StringBuilder query = new StringBuilder(@"
                SELECT DISTINCT
    ItemNumber_Cloud ItemNumber,
    ItemLookupCode_Trim BarCode,
    dpname
FROM TopSoft.dbo.ItemsData
WHERE 1 = 1
            ");

            SqlCommand cmd = new SqlCommand
            {
                Connection = con
            };

            // Filter by Items
            if (!string.IsNullOrWhiteSpace(items))
            {
                var itemList = items
                    .Split(',', StringSplitOptions.RemoveEmptyEntries)
                    .Select(x => x.Trim())
                    .Distinct()
                    .ToList();

                if (itemList.Any())
                {
                    List<string> parameters = new();

                    for (int i = 0; i < itemList.Count; i++)
                    {
                        string parameterName = $"@item{i}";
                        parameters.Add(parameterName);
                        cmd.Parameters.AddWithValue(parameterName, itemList[i]);
                    }

                    query.Append($" AND ItemLookupCode_Trim IN ({string.Join(",", parameters)})");
                }
            }

            // Filter by Categories
            if (!string.IsNullOrWhiteSpace(categories))
            {
                var categoryList = categories
                    .Split(',', StringSplitOptions.RemoveEmptyEntries)
                    .Select(x => x.Trim())
                    .Distinct()
                    .ToList();

                if (categoryList.Any())
                {
                    List<string> parameters = new();

                    for (int i = 0; i < categoryList.Count; i++)
                    {
                        string parameterName = $"@cat{i}";
                        parameters.Add(parameterName);
                        cmd.Parameters.AddWithValue(parameterName, categoryList[i]);
                    }

                    query.Append($" AND dpname IN ({string.Join(",", parameters)})");
                }
            }

            cmd.CommandText = query.ToString();

            List<object> data = new();

            using SqlDataReader reader = await cmd.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                data.Add(new
                {
                    ItemNumber = reader["ItemNumber"]?.ToString(),
                    BarCode = reader["BarCode"]?.ToString(),
                    Category = reader["dpname"]?.ToString()
                });
            }

            return Ok(new
            {
                success = true,
                count = data.Count,
                data
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new
            {
                success = false,
                message = ex.Message
            });
        }
    }
}

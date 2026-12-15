using Microsoft.Extensions.DependencyInjection;
using Reservations.Application.Availability;
using Reservations.Application.Customers;
using Reservations.Application.Employees;
using Reservations.Application.MenuItems;
using Reservations.Application.Orders;
using Reservations.Application.Reports;
using Reservations.Application.Reservations;
using Reservations.Application.Restaurants;
using Reservations.Application.Tables;

namespace Reservations.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<RestaurantService>();
        services.AddScoped<TableService>();
        services.AddScoped<MenuItemService>();
        services.AddScoped<EmployeeService>();
        services.AddScoped<CustomerService>();
        services.AddScoped<AvailabilityService>();
        services.AddScoped<ReportService>();
        services.AddScoped<ReservationService>();
        services.AddScoped<OrderService>();
        return services;
    }
}

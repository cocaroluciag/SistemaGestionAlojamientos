using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SistemaReservasHotel.Data;
using SistemaReservasHotel.Models;
using SistemaReservasHotel.Services;

var builder = WebApplication.CreateBuilder(args);

// Configuración de la base de datos
builder.Services.AddDbContext<HotelDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("ConexionHotel")));

// Inyección de dependencias de servicios
builder.Services.AddScoped<IReservaService, ReservaService>();
builder.Services.AddScoped<IEmailService, EmailService>();

// Configuración de Identity
builder.Services.AddDefaultIdentity<ApplicationUser>(options =>
{
    options.SignIn.RequireConfirmedAccount = false;

    options.Password.RequiredLength = 6;
    options.Password.RequireDigit = false;
    options.Password.RequireUppercase = false;
    options.Password.RequireNonAlphanumeric = false;
})
.AddRoles<IdentityRole>()
.AddEntityFrameworkStores<HotelDbContext>();

// Configurar las rutas personalizadas de Identity
builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Cuenta/Login";
});

// Configuración MVC
builder.Services.AddControllersWithViews();

var app = builder.Build();

// Inicializador desactivado temporalmente.
// Se utiliza la base de datos compartida con la demo.
// No ejecutar IdentitySeeder durante las pruebas.

// Configuración del entorno
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.MapRazorPages();

app.Run();
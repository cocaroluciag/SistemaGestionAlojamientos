using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;
using SistemaReservasHotel.Data;
using SistemaReservasHotel.Models;
using SistemaReservasHotel.ViewModels;
using SistemaReservasHotel.Services;

namespace SistemaReservasHotel.Controllers
{
    [Authorize(Roles = "Administrador,Cliente")]
    public class ReservaController : Controller
    {
        private readonly HotelDbContext _context;
        private readonly IReservaService _reservaService;
        private readonly UserManager<ApplicationUser> _userManager;

        public ReservaController(
            HotelDbContext context,
            IReservaService reservaService,
            UserManager<ApplicationUser> userManager)
        {
            _context = context;
            _reservaService = reservaService;
            _userManager = userManager;
        }

        // GET: Reserva
        public async Task<IActionResult> Index(string buscar, int pagina = 1)
        {
            int registrosPorPagina = 5;

            if (pagina < 1)
                pagina = 1;

            var reservas = _context.Reservas
                .Include(r => r.Habitacion)
                    .ThenInclude(h => h!.TipoHabitacion)
                .Include(r => r.EstadoReserva)
                .Include(r => r.Usuario)
                .AsQueryable();

            if (!User.IsInRole("Administrador"))
            {
                var usuarioId = User.FindFirstValue(
                    ClaimTypes.NameIdentifier);

                reservas = reservas.Where(
                    r => r.UsuarioId == usuarioId);
            }

            if (!string.IsNullOrWhiteSpace(buscar))
            {
                reservas = reservas.Where(r =>
                    r.Habitacion!.Numero.Contains(buscar) ||
                    r.EstadoReserva!.Nombre.Contains(buscar) ||
                    r.Usuario!.Email!.Contains(buscar));
            }

            int totalRegistros = await reservas.CountAsync();

            int totalPaginas = (int)Math.Ceiling(
                totalRegistros / (double)registrosPorPagina);

            if (pagina > totalPaginas && totalPaginas > 0)
            {
                return RedirectToAction(
                    nameof(Index),
                    new { buscar, pagina = 1 });
            }

            var resultado = await reservas
                .OrderByDescending(r => r.FechaIngreso)
                .Skip((pagina - 1) * registrosPorPagina)
                .Take(registrosPorPagina)
                .ToListAsync();

            var idsReservas = resultado.Select(r => r.Id).ToList();

            var reservasConPagos = await _context.Pagos
                .Where(p => idsReservas.Contains(p.ReservaId))
                .Select(p => p.ReservaId)
                .Distinct()
                .ToListAsync();

            var reservasConServicios = await _context.ReservasServicios
                .Where(rs => idsReservas.Contains(rs.ReservaId))
                .Select(rs => rs.ReservaId)
                .Distinct()
                .ToListAsync();

            // Calcular el total de servicios contratados por reserva.
            var totalesServicios = await _context.ReservasServicios
                .Where(rs => idsReservas.Contains(rs.ReservaId))
                .GroupBy(rs => rs.ReservaId)
                .Select(g => new
                {
                    ReservaId = g.Key,
                    Total = g.Sum(rs => rs.PrecioAplicado * rs.Cantidad)
                })
                .ToDictionaryAsync(x => x.ReservaId, x => x.Total);

            // Calcular únicamente los pagos confirmados.
            var totalesPagados = await _context.Pagos
                .Where(p =>
                    idsReservas.Contains(p.ReservaId) &&
                    p.Pagado)
                .GroupBy(p => p.ReservaId)
                .Select(g => new
                {
                    ReservaId = g.Key,
                    Total = g.Sum(p => p.Monto)
                })
                .ToDictionaryAsync(x => x.ReservaId, x => x.Total);

            ViewBag.ReservasConPagos = reservasConPagos;
            ViewBag.ReservasConServicios = reservasConServicios;
            ViewBag.TotalesServicios = totalesServicios;
            ViewBag.TotalesPagados = totalesPagados;

            ViewBag.PaginaActual = pagina;
            ViewBag.TotalPaginas = totalPaginas;
            ViewBag.Buscar = buscar;

            return View(resultado);
        }

        // GET: Reserva/Calendario
        public async Task<IActionResult> Calendario(
            int? mes,
            int? anio,
            int? habitacionId)
        {
            int mesSeleccionado = mes ?? DateTime.Today.Month;
            int anioSeleccionado = anio ?? DateTime.Today.Year;

            if (mesSeleccionado < 1 || mesSeleccionado > 12 ||
                anioSeleccionado < 2000 || anioSeleccionado > 2100)
            {
                return BadRequest("El mes o el año seleccionado no son válidos.");
            }

            DateTime primerDiaMes = new DateTime(
                anioSeleccionado, mesSeleccionado, 1);

            // El calendario comienza los lunes y muestra seis semanas.
            int diasAntes = ((int)primerDiaMes.DayOfWeek + 6) % 7;
            DateTime fechaInicio = primerDiaMes.AddDays(-diasAntes);
            DateTime fechaFin = fechaInicio.AddDays(42);

            var habitaciones = await _context.Habitaciones
                .Include(h => h.TipoHabitacion)
                .OrderBy(h => h.Numero)
                .ToListAsync();

            var consulta = _context.Reservas
                .Include(r => r.Habitacion)
                    .ThenInclude(h => h!.TipoHabitacion)
                .Include(r => r.EstadoReserva)
                .Include(r => r.Usuario)
                .Where(r =>
                    r.FechaIngreso < fechaFin &&
                    r.FechaSalida > fechaInicio &&
                    (r.EstadoReservaId == 1 ||
                     r.EstadoReservaId == 2 ||
                     r.EstadoReservaId == 4));

            // El cliente solamente puede consultar sus propias reservas.
            if (!User.IsInRole("Administrador"))
            {
                var usuarioId = User.FindFirstValue(
                    ClaimTypes.NameIdentifier);

                consulta = consulta.Where(r => r.UsuarioId == usuarioId);
            }

            if (habitacionId.HasValue)
            {
                consulta = consulta.Where(
                    r => r.HabitacionId == habitacionId.Value);
            }

            var reservas = await consulta
                .OrderBy(r => r.FechaIngreso)
                .ToListAsync();

            var modelo = new CalendarioViewModel
            {
                MesActual = primerDiaMes,
                HabitacionId = habitacionId,
                Habitaciones = habitaciones.Select(h => new SelectListItem
                {
                    Value = h.Id.ToString(),
                    Text = h.Numero + " - " +
                           (h.TipoHabitacion != null
                               ? h.TipoHabitacion.Nombre
                               : "Sin categoría")
                }).ToList()
            };

            for (int i = 0; i < 42; i++)
            {
                DateTime fecha = fechaInicio.AddDays(i);

                var dia = new CalendarioDiaViewModel
                {
                    Fecha = fecha,
                    EsDelMesActual = fecha.Month == mesSeleccionado
                                     && fecha.Year == anioSeleccionado
                };

                dia.Reservas = reservas
                    .Where(r =>
                        fecha.Date >= r.FechaIngreso.Date &&
                        fecha.Date <= r.FechaSalida.Date)
                    .Select(r => new CalendarioReservaViewModel
                    {
                        ReservaId = r.Id,
                        Alojamiento = r.Habitacion != null
                            ? r.Habitacion.Numero
                            : "Sin alojamiento",
                        Huesped = r.Usuario != null
                            ? r.Usuario.Email ?? "Sin datos"
                            : "Sin datos",
                        FechaIngreso = r.FechaIngreso,
                        FechaSalida = r.FechaSalida,
                        Estado = r.EstadoReserva != null
                            ? r.EstadoReserva.Nombre
                            : "Sin estado",
                        EstadoReservaId = r.EstadoReservaId
                    })
                    .ToList();

                modelo.Dias.Add(dia);
            }

            return View(modelo);
        }

        // GET: Reserva/Details/5
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null)
                return NotFound();

            var reserva = await _context.Reservas
                .Include(r => r.Habitacion)
                    .ThenInclude(h => h!.TipoHabitacion)
                .Include(r => r.EstadoReserva)
                .Include(r => r.Usuario)
                .FirstOrDefaultAsync(r => r.Id == id);

            if (reserva == null)
                return NotFound();

            // El cliente solamente puede consultar sus propias reservas.
            if (!User.IsInRole("Administrador") &&
                reserva.UsuarioId != User.FindFirstValue(
                    ClaimTypes.NameIdentifier))
            {
                return Forbid();
            }

            // Calcular el total de los servicios contratados.
            decimal totalServicios = await _context.ReservasServicios
                .Where(rs => rs.ReservaId == reserva.Id)
                .SumAsync(rs =>
                    (decimal?)(rs.PrecioAplicado * rs.Cantidad)) ?? 0m;

            // Calcular el total general.
            decimal totalGeneral =
                _reservaService.CalcularTotalReserva(
                    reserva.PrecioTotal,
                    totalServicios);

            ViewBag.TotalServicios = totalServicios;
            ViewBag.TotalGeneral = totalGeneral;

            // Cargar el detalle de los servicios.
            ViewBag.Servicios = await _context.ReservasServicios
                .Include(rs => rs.Servicio)
                .Where(rs => rs.ReservaId == reserva.Id)
                .ToListAsync();

            // Cargar el historial completo de pagos.
            var pagos = await _context.Pagos
                .Where(p => p.ReservaId == reserva.Id)
                .OrderByDescending(p => p.FechaPago)
                .ThenByDescending(p => p.Id)
                .ToListAsync();

            ViewBag.Pagos = pagos;

            // Solamente los pagos confirmados cuentan como dinero recibido.
            decimal totalPagado = pagos
                .Where(p => p.Pagado)
                .Sum(p => p.Monto);

            // El saldo pendiente nunca debe mostrarse como negativo.
            decimal saldoPendiente = Math.Max(
                0m,
                totalGeneral - totalPagado);

            string estadoPago;

            if (totalPagado <= 0)
            {
                estadoPago = "Sin pagar";
            }
            else if (totalPagado >= totalGeneral)
            {
                estadoPago = "Pagada";
            }
            else
            {
                estadoPago = "Parcialmente pagada";
            }

            ViewBag.TotalPagado = totalPagado;
            ViewBag.SaldoPendiente = saldoPendiente;
            ViewBag.EstadoPago = estadoPago;

            // Determinar si el administrador puede modificar la reserva.
            ViewBag.PuedeModificar =
                User.IsInRole("Administrador") &&
                await PuedeModificarReservaAsync(reserva);

            return View(reserva);
        }

        // GET: Reserva/Create
        public async Task<IActionResult> Create()
        {
            var modelo = new ReservaCreateViewModel();

            await CargarDatosReserva(modelo);

            return View(modelo);
        }

        // POST: Reserva/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(
            ReservaCreateViewModel modelo)
        {
            if (modelo.FechaIngreso.Date < DateTime.Today)
            {
                ModelState.AddModelError(
                    nameof(modelo.FechaIngreso),
                    "La fecha de ingreso no puede ser anterior a hoy.");
            }

            if (modelo.FechaSalida.Date <= modelo.FechaIngreso.Date)
            {
                ModelState.AddModelError(
                    nameof(modelo.FechaSalida),
                    "La fecha de salida debe ser posterior al ingreso.");
            }

            var habitacion = await _context.Habitaciones
                .Include(h => h.TipoHabitacion)
                .FirstOrDefaultAsync(h =>
                    h.Id == modelo.HabitacionId &&
                    h.TipoHabitacionId == modelo.TipoHabitacionId);

            if (habitacion == null || !habitacion.Disponible)
            {
                ModelState.AddModelError(
                    nameof(modelo.HabitacionId),
                    "Seleccioná una habitación disponible del tipo elegido.");
            }

            if (habitacion?.TipoHabitacion != null &&
                modelo.CantidadHuespedes >
                habitacion.TipoHabitacion.Capacidad)
            {
                ModelState.AddModelError(
                    nameof(modelo.CantidadHuespedes),
                    "La habitación no tiene capacidad para esa cantidad de huéspedes.");
            }

            if (habitacion != null &&
                modelo.FechaSalida.Date > modelo.FechaIngreso.Date)
            {
                bool existeReserva = await _context.Reservas.AnyAsync(r =>
                    r.HabitacionId == modelo.HabitacionId &&
                    r.EstadoReservaId != 3 &&
                    r.FechaIngreso < modelo.FechaSalida &&
                    r.FechaSalida > modelo.FechaIngreso);

                if (existeReserva)
                {
                    ModelState.AddModelError(
                        nameof(modelo.HabitacionId),
                        "La habitación ya está reservada para esas fechas.");
                }
            }

            string? usuarioReservaId;

            if (User.IsInRole("Administrador"))
            {
                usuarioReservaId = modelo.UsuarioId;

                var cliente = string.IsNullOrWhiteSpace(usuarioReservaId)
                    ? null
                    : await _userManager.FindByIdAsync(usuarioReservaId);

                if (cliente == null ||
                    !await _userManager.IsInRoleAsync(cliente, "Cliente"))
                {
                    ModelState.AddModelError(
                        nameof(modelo.UsuarioId),
                        "Seleccioná un cliente registrado válido.");
                }
            }
            else
            {
                usuarioReservaId = User.FindFirstValue(
                    ClaimTypes.NameIdentifier);

                if (string.IsNullOrEmpty(usuarioReservaId))
                {
                    ModelState.AddModelError(
                        "",
                        "Debés iniciar sesión para realizar una reserva.");
                }
            }

            if (!ModelState.IsValid)
            {
                await CargarDatosReserva(modelo);
                return View(modelo);
            }

            // El precio definitivo siempre se calcula en el servidor.
            var precioPorNoche =
                habitacion!.TipoHabitacion!.PrecioPorNoche;

            var cantidadNoches = (
                modelo.FechaSalida.Date -
                modelo.FechaIngreso.Date).Days;

            var precioTotal = precioPorNoche * cantidadNoches;

            var reserva = new Reserva
            {
                FechaIngreso = modelo.FechaIngreso,
                FechaSalida = modelo.FechaSalida,
                CantidadHuespedes = modelo.CantidadHuespedes,
                HabitacionId = modelo.HabitacionId,
                EstadoReservaId = 1,
                UsuarioId = usuarioReservaId!,
                PrecioTotal = precioTotal,
                Observaciones = modelo.Observaciones
            };

            try
            {
                _context.Reservas.Add(reserva);
                await _context.SaveChangesAsync();

                TempData["Mensaje"] =
                    "La reserva se creó correctamente.";

                return RedirectToAction(nameof(Index));
            }
            catch (DbUpdateException)
            {
                ModelState.AddModelError(
                    "",
                    "No se pudo guardar la reserva. Verificá los datos e intentá nuevamente.");

                await CargarDatosReserva(modelo);
                return View(modelo);
            }
        }

        // GET: Reserva/Edit/5
        public async Task<IActionResult> Edit(int? id)
        {
            if (!User.IsInRole("Administrador"))
                return Forbid();

            if (id == null)
                return NotFound();

            var reserva = await _context.Reservas.FindAsync(id);

            if (reserva == null)
                return NotFound();

            if (!await PuedeModificarReservaAsync(reserva))
            {
                TempData["Error"] =
                    "No se puede modificar esta reserva. Solo se permiten reservas pendientes o confirmadas, futuras y sin pagos ni servicios asociados.";

                return RedirectToAction(nameof(Index));
            }

            CargarListas(
                reserva.HabitacionId,
                reserva.EstadoReservaId);

            return View(reserva);
        }

        // POST: Reserva/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(
            int id,
            Reserva reserva)
        {
            if (!User.IsInRole("Administrador"))
                return Forbid();

            if (id != reserva.Id)
                return NotFound();

            var reservaExistente =
                await _context.Reservas.FindAsync(id);

            if (reservaExistente == null)
                return NotFound();

            if (!await PuedeModificarReservaAsync(reservaExistente))
            {
                TempData["Error"] =
                    "No se puede modificar esta reserva. Solo se permiten reservas pendientes o confirmadas, futuras y sin pagos ni servicios asociados.";

                return RedirectToAction(nameof(Index));
            }

            reserva.UsuarioId = reservaExistente.UsuarioId;
            ModelState.Remove(nameof(Reserva.UsuarioId));

            reserva.PrecioTotal = reservaExistente.PrecioTotal;
            ModelState.Remove(nameof(Reserva.PrecioTotal));

            if (reserva.FechaIngreso.Date < DateTime.Today)
            {
                ModelState.AddModelError(
                    nameof(reserva.FechaIngreso),
                    "La fecha de ingreso no puede ser anterior a hoy.");
            }

            if (reserva.FechaSalida.Date <= reserva.FechaIngreso.Date)
            {
                ModelState.AddModelError(
                    nameof(reserva.FechaSalida),
                    "La fecha de salida debe ser posterior al ingreso.");
            }

            var habitacion = await _context.Habitaciones
                .Include(h => h.TipoHabitacion)
                .FirstOrDefaultAsync(h =>
                    h.Id == reserva.HabitacionId);

            if (habitacion == null ||
                (!habitacion.Disponible &&
                 habitacion.Id != reservaExistente.HabitacionId))
            {
                ModelState.AddModelError(
                    nameof(reserva.HabitacionId),
                    "La habitación seleccionada no está disponible.");
            }
            else if (habitacion.TipoHabitacion == null)
            {
                ModelState.AddModelError(
                    nameof(reserva.HabitacionId),
                    "La habitación seleccionada no tiene un tipo válido.");
            }

            if (habitacion?.TipoHabitacion != null &&
                reserva.CantidadHuespedes >
                habitacion.TipoHabitacion.Capacidad)
            {
                ModelState.AddModelError(
                    nameof(reserva.CantidadHuespedes),
                    "La habitación no tiene capacidad para esa cantidad de huéspedes.");
            }

            if (habitacion != null &&
                reserva.FechaSalida.Date > reserva.FechaIngreso.Date)
            {
                bool existeReserva = await _context.Reservas.AnyAsync(r =>
                    r.Id != id &&
                    r.HabitacionId == reserva.HabitacionId &&
                    r.EstadoReservaId != 3 &&
                    r.FechaIngreso < reserva.FechaSalida &&
                    r.FechaSalida > reserva.FechaIngreso);

                if (existeReserva)
                {
                    ModelState.AddModelError(
                        nameof(reserva.HabitacionId),
                        "La habitación ya está reservada para esas fechas.");
                }
            }

            bool estadoValido = await _context.EstadosReserva
                .AnyAsync(e =>
                    e.Id == reserva.EstadoReservaId &&
                    (e.Id == 1 || e.Id == 2));

            if (!estadoValido)
            {
                ModelState.AddModelError(
                    nameof(reserva.EstadoReservaId),
                    "Seleccioná un estado válido.");
            }

            if (ModelState.IsValid)
            {
                bool cambioFechasOHabitacion =
                    reservaExistente.HabitacionId != reserva.HabitacionId ||
                    reservaExistente.FechaIngreso.Date != reserva.FechaIngreso.Date ||
                    reservaExistente.FechaSalida.Date != reserva.FechaSalida.Date;

                reservaExistente.FechaIngreso = reserva.FechaIngreso;
                reservaExistente.FechaSalida = reserva.FechaSalida;
                reservaExistente.CantidadHuespedes = reserva.CantidadHuespedes;
                reservaExistente.HabitacionId = reserva.HabitacionId;
                reservaExistente.Observaciones = reserva.Observaciones;
                reservaExistente.EstadoReservaId = reserva.EstadoReservaId;

                if (cambioFechasOHabitacion)
                {
                    int cantidadNoches = (
                        reserva.FechaSalida.Date -
                        reserva.FechaIngreso.Date).Days;

                    reservaExistente.PrecioTotal =
                        habitacion!.TipoHabitacion!.PrecioPorNoche *
                        cantidadNoches;
                }

                try
                {
                    await _context.SaveChangesAsync();

                    TempData["Mensaje"] =
                        "La reserva se actualizó correctamente.";

                    return RedirectToAction(nameof(Index));
                }
                catch (DbUpdateException)
                {
                    ModelState.AddModelError(
                        "",
                        "No se pudieron guardar los cambios de la reserva. Intentá nuevamente.");
                }
            }

            CargarListas(
                reserva.HabitacionId,
                reserva.EstadoReservaId);

            return View(reserva);
        }

        // POST: Reserva/Cancelar/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Cancelar(int id)
        {
            var reserva = await _context.Reservas
                .FirstOrDefaultAsync(r => r.Id == id);

            if (reserva == null)
                return NotFound();

            bool esAdministrador =
                User.IsInRole("Administrador");

            if (!esAdministrador &&
                reserva.UsuarioId != User.FindFirstValue(
                    ClaimTypes.NameIdentifier))
            {
                return Forbid();
            }

            if (reserva.EstadoReservaId != 1 &&
                reserva.EstadoReservaId != 2)
            {
                TempData["Error"] =
                    "Solamente se pueden cancelar reservas pendientes o confirmadas.";

                return RedirectToAction(nameof(Index));
            }

            if (reserva.FechaIngreso.Date <= DateTime.Today)
            {
                TempData["Error"] =
                    "No se puede cancelar una reserva cuya fecha de ingreso ya comenzó.";

                return RedirectToAction(nameof(Index));
            }

            reserva.EstadoReservaId = 3;

            try
            {
                await _context.SaveChangesAsync();

                TempData["Mensaje"] =
                    "La reserva se canceló correctamente.";
            }
            catch (DbUpdateException)
            {
                TempData["Error"] =
                    "No se pudo cancelar la reserva. Intentá nuevamente.";
            }

            return RedirectToAction(nameof(Index));
        }

        // POST: Reserva/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            if (!User.IsInRole("Administrador"))
                return Forbid();

            var reserva = await _context.Reservas.FindAsync(id);

            if (reserva == null)
                return NotFound();

            if (reserva.EstadoReservaId == 4)
            {
                TempData["Error"] =
                    "No se pueden eliminar reservas finalizadas porque forman parte del historial del hotel.";

                return RedirectToAction(nameof(Index));
            }

            bool tienePagos = await _context.Pagos
                .AnyAsync(p => p.ReservaId == id);

            bool tieneServicios = await _context.ReservasServicios
                .AnyAsync(rs => rs.ReservaId == id);

            if (tienePagos || tieneServicios)
            {
                TempData["Error"] =
                    "No se puede eliminar esta reserva porque tiene pagos o servicios asociados. Conservá la reserva como registro histórico.";

                return RedirectToAction(nameof(Index));
            }

            _context.Reservas.Remove(reserva);

            try
            {
                await _context.SaveChangesAsync();

                TempData["Mensaje"] =
                    "La reserva se eliminó correctamente.";
            }
            catch (DbUpdateException)
            {
                TempData["Error"] =
                    "No se pudo eliminar la reserva. Puede tener otros registros asociados.";
            }

            return RedirectToAction(nameof(Index));
        }

        // DROPDOWN ANIDADO
        [HttpGet]
        public async Task<IActionResult> ObtenerHabitaciones(
            int tipoHabitacionId)
        {
            var habitaciones = await _context.Habitaciones
                .Include(h => h.TipoHabitacion)
                .Where(h =>
                    h.TipoHabitacionId == tipoHabitacionId &&
                    h.Disponible)
                .Select(h => new
                {
                    id = h.Id,
                    numero = h.Numero,
                    precioPorNoche = h.TipoHabitacion!.PrecioPorNoche
                })
                .ToListAsync();

            return Json(habitaciones);
        }

        // Cargar tipos, habitaciones y clientes para el formulario.
        private async Task CargarDatosReserva(
            ReservaCreateViewModel modelo)
        {
            modelo.TiposHabitacion =
                await _context.TiposHabitacion
                    .Select(t => new SelectListItem
                    {
                        Value = t.Id.ToString(),
                        Text = t.Nombre
                    })
                    .ToListAsync();

            var habitaciones = await _context.Habitaciones
                .Include(h => h.TipoHabitacion)
                .Where(h =>
                    h.Disponible &&
                    h.TipoHabitacionId == modelo.TipoHabitacionId)
                .ToListAsync();

            modelo.Habitaciones = habitaciones
                .Select(h => new SelectListItem
                {
                    Value = h.Id.ToString(),
                    Text = $"{h.Numero} - {h.TipoHabitacion!.PrecioPorNoche.ToString("C", new System.Globalization.CultureInfo("es-AR"))} por noche"
                })
                .ToList();

            if (User.IsInRole("Administrador"))
            {
                var clientes =
                    await _userManager.GetUsersInRoleAsync("Cliente");

                modelo.Clientes = clientes
                    .OrderBy(c => c.Nombre)
                    .Select(c => new SelectListItem
                    {
                        Value = c.Id,
                        Text = $"{c.Nombre} ({c.Email})"
                    })
                    .ToList();
            }
        }

        // Cargar listas para editar una reserva.
        private void CargarListas(
            int? habitacionSeleccionada = null,
            int? estadoSeleccionado = null)
        {
            ViewBag.HabitacionId = new SelectList(
                _context.Habitaciones
                    .Where(h =>
                        h.Disponible ||
                        h.Id == habitacionSeleccionada)
                    .ToList(),
                "Id",
                "Numero",
                habitacionSeleccionada
            );

            ViewBag.EstadoReservaId = new SelectList(
                _context.EstadosReserva
                    .Where(e => e.Id == 1 || e.Id == 2)
                    .ToList(),
                "Id",
                "Nombre",
                estadoSeleccionado
            );
        }

        // Verificar si una reserva todavía puede modificarse.
        private async Task<bool> PuedeModificarReservaAsync(
            Reserva reserva)
        {
            if (reserva.EstadoReservaId != 1 &&
                reserva.EstadoReservaId != 2)
            {
                return false;
            }

            if (reserva.FechaIngreso.Date <= DateTime.Today)
                return false;

            bool tienePagos = await _context.Pagos
                .AnyAsync(p => p.ReservaId == reserva.Id);

            if (tienePagos)
                return false;

            bool tieneServicios = await _context.ReservasServicios
                .AnyAsync(rs => rs.ReservaId == reserva.Id);

            if (tieneServicios)
                return false;

            return true;
        }
    }
}
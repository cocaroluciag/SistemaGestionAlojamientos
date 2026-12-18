namespace SistemaReservasHotel.ViewModels
{
    public class CalendarioViewModel
    {
        public DateTime MesActual { get; set; }

        public int? HabitacionId { get; set; }

        public List<CalendarioDiaViewModel> Dias { get; set; }
            = new List<CalendarioDiaViewModel>();

        public List<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem>
            Habitaciones { get; set; }
            = new List<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem>();
    }

    public class CalendarioDiaViewModel
    {
        public DateTime Fecha { get; set; }

        public bool EsDelMesActual { get; set; }

        public List<CalendarioReservaViewModel> Reservas { get; set; }
            = new List<CalendarioReservaViewModel>();
    }

    public class CalendarioReservaViewModel
    {
        public int ReservaId { get; set; }

        public string Alojamiento { get; set; } = string.Empty;

        public string Huesped { get; set; } = string.Empty;

        public DateTime FechaIngreso { get; set; }

        public DateTime FechaSalida { get; set; }

        public string Estado { get; set; } = string.Empty;

        public int EstadoReservaId { get; set; }
    }
}

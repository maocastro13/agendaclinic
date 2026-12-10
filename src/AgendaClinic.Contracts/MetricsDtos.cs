using System;
using System.Collections.Generic;

namespace AgendaClinic.Contracts
{
    /// <summary>Operational metrics of one clinic (or all of them, for admins) over a date range.</summary>
    public class MetricsDto
    {
        /// <summary>First day of the range.</summary>
        public DateTime From { get; set; }
        /// <summary>Last day of the range (inclusive).</summary>
        public DateTime To { get; set; }
        /// <summary>Clinic the figures belong to, or null when they cover every clinic.</summary>
        public int? ClinicId { get; set; }
        /// <summary>Appointments that were not cancelled.</summary>
        public int Appointments { get; set; }
        /// <summary>Cancelled appointments.</summary>
        public int Cancelled { get; set; }
        /// <summary>Cancelled ÷ all appointments (0–1).</summary>
        public double CancellationRate { get; set; }
        /// <summary>Virtual ÷ non-cancelled appointments (0–1).</summary>
        public double VirtualShare { get; set; }
        /// <summary>Booked minutes ÷ scheduled minutes over every doctor and clinic in scope (0–1).</summary>
        public double Occupancy { get; set; }
        /// <summary>Occupancy per doctor and clinic.</summary>
        public List<OccupancyDto> OccupancyByDoctor { get; set; } = new List<OccupancyDto>();
        /// <summary>Non-cancelled appointments per day, every day of the range included.</summary>
        public List<DailyCountDto> AppointmentsPerDay { get; set; } = new List<DailyCountDto>();
        /// <summary>Most booked procedures, best first (at most five).</summary>
        public List<NamedCountDto> TopProcedures { get; set; } = new List<NamedCountDto>();
    }

    /// <summary>How much of a doctor's working time at a clinic is booked.</summary>
    public class OccupancyDto
    {
        /// <summary>Doctor.</summary>
        public int DoctorId { get; set; }
        /// <summary>Doctor's name.</summary>
        public string DoctorName { get; set; } = string.Empty;
        /// <summary>Clinic.</summary>
        public int ClinicId { get; set; }
        /// <summary>Clinic's name.</summary>
        public string ClinicName { get; set; } = string.Empty;
        /// <summary>Working minutes in the range according to the doctor's schedule.</summary>
        public int ScheduledMinutes { get; set; }
        /// <summary>Minutes of non-cancelled appointments, buffers included.</summary>
        public int BookedMinutes { get; set; }
        /// <summary>Booked ÷ scheduled (0–1; can exceed 1 only if bookings were made outside the schedule).</summary>
        public double Occupancy { get; set; }
    }

    /// <summary>A count for one day.</summary>
    public class DailyCountDto
    {
        /// <summary>Day.</summary>
        public DateTime Date { get; set; }
        /// <summary>Count.</summary>
        public int Count { get; set; }
    }

    /// <summary>A count for a named item.</summary>
    public class NamedCountDto
    {
        /// <summary>Name.</summary>
        public string Name { get; set; } = string.Empty;
        /// <summary>Count.</summary>
        public int Count { get; set; }
    }
}

using AgendaClinic.Application.Security;
using AgendaClinic.Domain.Entities;
using AgendaClinic.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace AgendaClinic.Infrastructure.Persistence;

/// <summary>Demo API keys of the seeded clinics. They are public demo values, not secrets.</summary>
public static class DevClinicKeys
{
    /// <summary>Key of "Sede Chicó" (clinic 1).</summary>
    public const string Chico = "chico-dev-key";
    /// <summary>Key of "Sede Usaquén" (clinic 2).</summary>
    public const string Usaquen = "usaquen-dev-key";
    /// <summary>Key of "Sede Salitre" (clinic 3).</summary>
    public const string Salitre = "salitre-dev-key";
}

/// <summary>Reference data inserted by the initial migration.</summary>
internal static class SeedData
{
    /// <summary>Highest id of the seeded patients; the demo reset removes the ones added later.</summary>
    public const int LastSeededPatientId = 9;

    private static readonly DayOfWeek[] MonWedFri = [DayOfWeek.Monday, DayOfWeek.Wednesday, DayOfWeek.Friday];
    private static readonly DayOfWeek[] TueThu = [DayOfWeek.Tuesday, DayOfWeek.Thursday];
    private static readonly DayOfWeek[] MonToFri =
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

    public static void Apply(ModelBuilder b)
    {
        b.Entity<Clinic>().HasData(
            new Clinic { Id = 1, Name = "Sede Chicó", Address = "Calle 93 # 15-40, Bogotá", ApiKeyHash = ApiKeyHasher.Hash(DevClinicKeys.Chico), Color = "#1E5AA8" },
            new Clinic { Id = 2, Name = "Sede Usaquén", Address = "Carrera 7 # 120-20, Bogotá", ApiKeyHash = ApiKeyHasher.Hash(DevClinicKeys.Usaquen), Color = "#0F766E" },
            new Clinic { Id = 3, Name = "Sede Salitre", Address = "Av. La Esperanza # 68-50, Bogotá", ApiKeyHash = ApiKeyHasher.Hash(DevClinicKeys.Salitre), Color = "#6D28D9" });

        b.Entity<ClinicTravelTime>().HasData(
            new ClinicTravelTime { FromClinicId = 1, ToClinicId = 2, Minutes = 25 },
            new ClinicTravelTime { FromClinicId = 2, ToClinicId = 1, Minutes = 25 },
            new ClinicTravelTime { FromClinicId = 1, ToClinicId = 3, Minutes = 40 },
            new ClinicTravelTime { FromClinicId = 3, ToClinicId = 1, Minutes = 40 },
            new ClinicTravelTime { FromClinicId = 2, ToClinicId = 3, Minutes = 50 },
            new ClinicTravelTime { FromClinicId = 3, ToClinicId = 2, Minutes = 50 });

        b.Entity<Doctor>().HasData(
            new Doctor { Id = 1, FullName = "Dra. Laura Pérez", Specialty = "Cirugía plástica", PhotoUrl = "doctors/1.png", IcsToken = "3f9a1c7e5b2d4f80a6c1e9d37b5f2a41" },
            new Doctor { Id = 2, FullName = "Dr. Andrés Rincón", Specialty = "Dermatología estética", PhotoUrl = "doctors/2.png", IcsToken = "8b2e6d40c9f1a37e5d84b0f2c6a19e73" },
            new Doctor { Id = 3, FullName = "Dra. Camila Torres", Specialty = "Medicina estética", PhotoUrl = "doctors/3.png", IcsToken = "c47d0a95e2b8f163a9d5c01e7f4b82d6" },
            new Doctor { Id = 4, FullName = "Dr. Felipe Mora", Specialty = "Cirugía plástica", PhotoUrl = "doctors/4.png", IcsToken = "5e81b3f7a0d62c94e7b1f58a3d09c6e2" });

        b.Entity<DoctorClinicSchedule>().HasData(BuildSchedules());

        b.Entity<Procedure>().HasData(
            new Procedure { Id = 1, Name = "Consulta de valoración", DurationMinutes = 30, BufferAfterMinutes = 10, Color = "#1E5AA8" },
            new Procedure { Id = 2, Name = "Aplicación de toxina botulínica", DurationMinutes = 30, BufferAfterMinutes = 15, Color = "#7C3AED" },
            new Procedure { Id = 3, Name = "Relleno con ácido hialurónico", DurationMinutes = 45, BufferAfterMinutes = 15, Color = "#DB2777" },
            new Procedure { Id = 4, Name = "Rinoplastia", DurationMinutes = 180, BufferAfterMinutes = 60, Color = "#B91C1C" },
            new Procedure { Id = 5, Name = "Liposucción", DurationMinutes = 150, BufferAfterMinutes = 60, Color = "#EA580C" },
            new Procedure { Id = 6, Name = "Control posoperatorio", DurationMinutes = 20, BufferAfterMinutes = 10, Color = "#0F766E" });

        b.Entity<Patient>().HasData(
            new Patient { Id = 1, ClinicId = 1, FullName = "María Fernanda Gómez", DocumentId = "52418736", Phone = "3105551201", Email = "maria.gomez@example.com" },
            new Patient { Id = 2, ClinicId = 1, FullName = "Juan Sebastián Ruiz", DocumentId = "1020456789", Phone = "3115551202" },
            new Patient { Id = 3, ClinicId = 1, FullName = "Paola Andrea Martínez", DocumentId = "39654218", Phone = "3125551203", Email = "paola.martinez@example.com" },
            new Patient { Id = 4, ClinicId = 2, FullName = "Carlos Eduardo Vargas", DocumentId = "79845123", Phone = "3135551204" },
            new Patient { Id = 5, ClinicId = 2, FullName = "Diana Carolina Ortiz", DocumentId = "1032547896", Phone = "3145551205", Email = "diana.ortiz@example.com" },
            new Patient { Id = 6, ClinicId = 2, FullName = "Santiago Herrera Lozano", DocumentId = "80123456", Phone = "3155551206" },
            new Patient { Id = 7, ClinicId = 3, FullName = "Natalia Cárdenas Rojas", DocumentId = "1015987654", Phone = "3165551207", Email = "natalia.cardenas@example.com" },
            new Patient { Id = 8, ClinicId = 3, FullName = "Andrés Felipe Salazar", DocumentId = "74125896", Phone = "3175551208" },
            new Patient { Id = 9, ClinicId = 3, FullName = "Luisa Marcela Castaño", DocumentId = "1098765432", Phone = "3185551209", Email = "luisa.castano@example.com" });

        b.Entity<ExternalCalendarLink>().HasData(
            new ExternalCalendarLink { Id = 1, DoctorId = 1, ExternalClinicName = "Clínica Estética del Country", Mode = ExternalSyncMode.Manual },
            new ExternalCalendarLink { Id = 2, DoctorId = 2, ExternalClinicName = "Dermacenter 127", Mode = ExternalSyncMode.Ics, IcsUrl = null });
    }

    private static List<DoctorClinicSchedule> BuildSchedules()
    {
        var list = new List<DoctorClinicSchedule>();
        var id = 1;

        void Add(int doctorId, int clinicId, IEnumerable<DayOfWeek> days, int startHour, int endHour)
        {
            foreach (var day in days)
            {
                list.Add(new DoctorClinicSchedule
                {
                    Id = id++,
                    DoctorId = doctorId,
                    ClinicId = clinicId,
                    DayOfWeek = day,
                    Start = TimeSpan.FromHours(startHour),
                    End = TimeSpan.FromHours(endHour),
                });
            }
        }

        Add(1, 1, MonWedFri, 8, 13);
        Add(1, 2, MonWedFri, 14, 18);
        Add(1, 2, TueThu, 8, 12);
        Add(2, 1, TueThu, 8, 17);
        Add(2, 3, MonWedFri, 8, 12);
        Add(2, 3, [DayOfWeek.Saturday], 8, 12);
        Add(3, 2, MonToFri, 8, 17);
        Add(4, 3, MonToFri, 9, 18);
        return list;
    }
}

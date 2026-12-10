using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace AgendaClinic.WinForms.Services
{
    /// <summary>Client configuration loaded from <c>appsettings.json</c> next to the executable.</summary>
    public class ClientSettings
    {
        /// <summary>File name of the configuration file.</summary>
        public const string FileName = "appsettings.json";

        /// <summary>API connection settings.</summary>
        public ApiSettings Api { get; set; } = new ApiSettings();

        /// <summary>Clinics the user can act as (demo keys).</summary>
        public List<ClinicEntry> Clinics { get; set; } = new List<ClinicEntry>();

        /// <summary>URL of the manual (README).</summary>
        public string ReadmeUrl { get; set; } = string.Empty;

        /// <summary>Seconds between automatic agenda refreshes (polling fallback).</summary>
        public int PollingSeconds { get; set; } = 30;

        /// <summary>API connection settings.</summary>
        public class ApiSettings
        {
            /// <summary>Base URL of the API.</summary>
            public string BaseUrl { get; set; } = "http://localhost:5138/";

            /// <summary>HTTP timeout in seconds.</summary>
            public int TimeoutSeconds { get; set; } = 15;
        }

        /// <summary>A clinic and the API key used to act as it.</summary>
        public class ClinicEntry
        {
            /// <summary>Display name.</summary>
            public string Name { get; set; } = string.Empty;

            /// <summary>API key sent in the clinic key header.</summary>
            public string Key { get; set; } = string.Empty;

            /// <summary>Text shown in combo boxes.</summary>
            public override string ToString()
            {
                return Name;
            }
        }

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        };

        /// <summary>Loads the settings; returns false and a Spanish message when the file is missing or invalid.</summary>
        /// <param name="settings">Loaded settings, or null on failure.</param>
        /// <param name="error">Spanish error message, or null on success.</param>
        public static bool TryLoad(out ClientSettings settings, out string error)
        {
            settings = null;
            error = null;
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, FileName);
            if (!File.Exists(path))
            {
                error = "No se encontró el archivo de configuración '" + FileName + "' en:\n" + path;
                return false;
            }

            try
            {
                settings = JsonSerializer.Deserialize<ClientSettings>(File.ReadAllText(path), JsonOptions);
            }
            catch (JsonException ex)
            {
                error = "El archivo '" + FileName + "' no es un JSON válido:\n" + ex.Message;
                return false;
            }

            if (settings == null || settings.Api == null || string.IsNullOrWhiteSpace(settings.Api.BaseUrl))
            {
                error = "Falta la dirección de la API (Api:BaseUrl) en '" + FileName + "'.";
                return false;
            }

            if (settings.Clinics == null || settings.Clinics.Count == 0)
            {
                error = "No hay sedes configuradas (Clinics) en '" + FileName + "'.";
                return false;
            }

            if (settings.PollingSeconds < 5)
            {
                settings.PollingSeconds = 30;
            }

            return true;
        }
    }
}

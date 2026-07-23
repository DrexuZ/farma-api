using System;
using System.Threading.Tasks;
using PharmCRM.Core.Interfaces;
using PharmCRM.Core.DTOs;

namespace PharmCRM.Infrastructure.Services
{
    public class MockFacturacionService : IFacturacionService
    {
        public async Task<FacturaResponseDTO> EmitirFacturaAsync(VentaRequestDTO venta)
        {
            // Simulamos el delay de red que tomaría comunicarse con los servidores de Impuestos
            // Esto es ideal para probar estados de carga (spinners) en el frontend de React
            int delaySimuladoMs = new Random().Next(800, 1500);
            await Task.Delay(delaySimuladoMs);

            // Generamos un formato de CUF simulado (Combinación de caracteres y la fecha actual)
            string cufSimulado = Guid.NewGuid().ToString("N").ToUpper() + DateTime.UtcNow.ToString("yyyyMMddHHmmss");
            string nroFactura = new Random().Next(1001, 9999).ToString();

            return new FacturaResponseDTO
            {
                Success = true,
                EstadoSiat = "MOCK_EMITIDA",
                Cuf = cufSimulado,
                NumeroFactura = nroFactura,
                // Endpoints preparados para la interfaz gráfica del POS
                EnlacePdfSimulado = $"https://api.pharmcrm.local/v1/facturas/preview/{cufSimulado}",
                CadenaQrSimulada = $"https://siat.impuestos.gob.bo/consulta/QR?nit=123456021&cuf={cufSimulado}&numero={nroFactura}"
            };
        }

        // [NEW] Implementación de anulación simulada
        public async Task<bool> AnularFacturaAsync(string cuf, string motivo)
        {
            // Simulamos retraso de comunicación con el SIAT de Impuestos
            await Task.Delay(800);
            return true;
        }
    }
}
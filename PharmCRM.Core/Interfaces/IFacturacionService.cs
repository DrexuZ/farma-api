using System.Threading.Tasks;
using PharmCRM.Core.DTOs;

namespace PharmCRM.Core.Interfaces
{
    public interface IFacturacionService
    {
        // Contrato preparado para recibir los datos de la venta y retornar la respuesta del SIAT
        Task<FacturaResponseDTO> EmitirFacturaAsync(VentaRequestDTO venta);

        // [NEW] Método para anular una factura en el SIAT
        Task<bool> AnularFacturaAsync(string cuf, string motivo);
    }
}
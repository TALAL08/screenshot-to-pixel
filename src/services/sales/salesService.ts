import { apiClient } from "@/services/api/apiClient";
import { endpoints } from "@/services/api/endpoints";
import type { ListParams, PaginatedResponse, WorkspacePageData } from "@/types/common.types";
import type { SalesCreateRequest, SalesInvoiceDto } from "@/types/sales.types";
import { formatShortDate } from "@/utils/format";

export const salesService = {
  getAll(params: ListParams = {}): Promise<PaginatedResponse<SalesInvoiceDto>> {
    return apiClient.get(endpoints.sales.list, { params });
  },

  getById(id: string): Promise<SalesInvoiceDto | undefined> {
    return apiClient.get(endpoints.sales.byId(id));
  },

  async getPageData(params: ListParams = {}): Promise<WorkspacePageData> {
    const result = await this.getAll(params);
    return {
      total: result.total,
      rows: result.items.map((sale) => ({
        id: sale.id,
        primary: sale.invoiceNumber,
        secondary: sale.customerName,
        reference: `${sale.itemCount} items`,
        activity: `Issued ${formatShortDate(sale.issueDate)}`,
        status: sale.status,
        amount: sale.total,
      })),
    };
  },

  create(data: SalesCreateRequest): Promise<SalesInvoiceDto> {
    return apiClient.post(endpoints.sales.list, data);
  },
};

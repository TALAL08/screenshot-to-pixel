import { apiClient } from "@/services/api/apiClient";
import { apiConfig } from "@/services/api/apiConfig";
import { endpoints } from "@/services/api/endpoints";
import { demoSales } from "@/services/demo/demoData";
import { paginateDemo } from "@/services/demo/list";
import type { ListParams, PaginatedResponse, WorkspacePageData } from "@/types/common.types";
import type { SalesCreateRequest, SalesInvoiceDto } from "@/types/sales.types";
import { formatShortDate } from "@/utils/format";

export const salesService = {
  getAll(params: ListParams = {}): Promise<PaginatedResponse<SalesInvoiceDto>> {
    if (apiConfig.baseUrl) return apiClient.get(endpoints.sales.list, { params });
    return Promise.resolve(paginateDemo(demoSales, params));
  },

  getById(id: string): Promise<SalesInvoiceDto | undefined> {
    if (apiConfig.baseUrl) return apiClient.get(endpoints.sales.byId(id));
    return Promise.resolve(demoSales.find((sale) => sale.id === id));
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

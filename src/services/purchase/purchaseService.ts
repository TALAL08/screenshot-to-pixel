import { apiClient } from "@/services/api/apiClient";
import { apiConfig } from "@/services/api/apiConfig";
import { endpoints } from "@/services/api/endpoints";
import { demoPurchases } from "@/services/demo/demoData";
import { paginateDemo } from "@/services/demo/list";
import type { ListParams, PaginatedResponse, WorkspacePageData } from "@/types/common.types";
import type { PurchaseCreateRequest, PurchaseDto } from "@/types/purchase.types";
import { formatShortDate } from "@/utils/format";

export const purchaseService = {
  getAll(params: ListParams = {}): Promise<PaginatedResponse<PurchaseDto>> {
    if (apiConfig.baseUrl) return apiClient.get(endpoints.purchases.list, { params });
    return Promise.resolve(paginateDemo(demoPurchases, params));
  },

  getById(id: string): Promise<PurchaseDto | undefined> {
    if (apiConfig.baseUrl) return apiClient.get(endpoints.purchases.byId(id));
    return Promise.resolve(demoPurchases.find((purchase) => purchase.id === id));
  },

  async getPageData(params: ListParams = {}): Promise<WorkspacePageData> {
    const result = await this.getAll(params);
    return {
      total: result.total,
      rows: result.items.map((purchase) => ({
        id: purchase.id,
        primary: purchase.purchaseNumber,
        secondary: purchase.vendorName,
        reference: `${purchase.itemCount} items`,
        activity: `Ordered ${formatShortDate(purchase.orderDate)}`,
        status: purchase.status,
        amount: purchase.total,
      })),
    };
  },

  create(data: PurchaseCreateRequest): Promise<PurchaseDto> {
    return apiClient.post(endpoints.purchases.list, data);
  },
};

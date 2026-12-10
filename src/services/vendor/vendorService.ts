import { apiClient } from "@/services/api/apiClient";
import { apiConfig } from "@/services/api/apiConfig";
import { demoVendors } from "@/services/demo/demoData";
import { paginateDemo } from "@/services/demo/list";
import type {
  LedgerEntryDto,
  ListParams,
  PaginatedResponse,
  WorkspacePageData,
} from "@/types/common.types";
import type { VendorCreateRequest, VendorDto } from "@/types/vendor.types";
import { formatShortDate } from "@/utils/format";

export const vendorService = {
  getAll(params: ListParams = {}): Promise<PaginatedResponse<VendorDto>> {
    if (apiConfig.baseUrl) return apiClient.get("/vendors", { params });
    return Promise.resolve(paginateDemo(demoVendors, params));
  },

  getById(id: string): Promise<VendorDto | undefined> {
    if (apiConfig.baseUrl) return apiClient.get(`/vendors/${id}`);
    return Promise.resolve(demoVendors.find((vendor) => vendor.id === id));
  },

  async getPageData(params: ListParams = {}): Promise<WorkspacePageData> {
    const result = await this.getAll(params);
    return {
      total: result.total,
      rows: result.items.map((vendor) => ({
        id: vendor.id,
        primary: vendor.company,
        secondary: vendor.name,
        reference: vendor.email,
        activity: `Last purchase ${formatShortDate(vendor.lastPurchaseAt)}`,
        status: vendor.status,
        amount: vendor.balanceDue,
      })),
    };
  },

  getLedger(id: string, params: ListParams = {}): Promise<PaginatedResponse<LedgerEntryDto>> {
    return apiClient.get(`/vendors/${id}/ledger`, { params });
  },

  create(data: VendorCreateRequest): Promise<VendorDto> {
    return apiClient.post("/vendors", data);
  },

  update(id: string, data: VendorCreateRequest): Promise<VendorDto> {
    return apiClient.put(`/vendors/${id}`, data);
  },

  delete(id: string): Promise<void> {
    return apiClient.delete(`/vendors/${id}`);
  },
};
import { apiClient } from "@/services/api/apiClient";
import { endpoints } from "@/services/api/endpoints";
import type {
  LedgerEntryDto,
  ListParams,
  PaginatedResponse,
  WorkspacePageData,
} from "@/types/common.types";
import type { CustomerCreateRequest, CustomerDto } from "@/types/customer.types";
import { formatShortDate } from "@/utils/format";

export const customerService = {
  getAll(params: ListParams = {}): Promise<PaginatedResponse<CustomerDto>> {
    return apiClient.get(endpoints.customers.list, { params });
  },

  getById(id: string): Promise<CustomerDto | undefined> {
    return apiClient.get(endpoints.customers.byId(id));
  },

  async getPageData(params: ListParams = {}): Promise<WorkspacePageData> {
    const result = await this.getAll(params);
    return {
      total: result.total,
      rows: result.items.map((customer) => ({
        id: customer.id,
        primary: customer.company,
        secondary: customer.name,
        reference: customer.phone ?? "—",
        activity: customer.lastActivityAt
          ? `Last order ${formatShortDate(customer.lastActivityAt)}`
          : "No orders yet",
        status: customer.status,
        amount: customer.balanceDue,
      })),
    };
  },

  getLedger(id: string, params: ListParams = {}): Promise<PaginatedResponse<LedgerEntryDto>> {
    return apiClient.get(endpoints.customers.ledger(id), { params });
  },

  create(data: CustomerCreateRequest): Promise<CustomerDto> {
    return apiClient.post(endpoints.customers.list, data);
  },

  update(id: string, data: CustomerCreateRequest): Promise<CustomerDto> {
    return apiClient.put(endpoints.customers.byId(id), data);
  },

  delete(id: string): Promise<void> {
    return apiClient.delete(endpoints.customers.byId(id));
  },
};

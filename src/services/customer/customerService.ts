import { apiClient } from "@/services/api/apiClient";
import { apiConfig } from "@/services/api/apiConfig";
import { endpoints } from "@/services/api/endpoints";
import { demoCustomers } from "@/services/demo/demoData";
import { paginateDemo } from "@/services/demo/list";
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
    if (apiConfig.baseUrl) {
      return apiClient.get(endpoints.customers.list, { params });
    }
    return Promise.resolve(paginateDemo(demoCustomers, params));
  },

  getById(id: string): Promise<CustomerDto | undefined> {
    if (apiConfig.baseUrl) return apiClient.get(endpoints.customers.byId(id));
    return Promise.resolve(demoCustomers.find((customer) => customer.id === id));
  },

  async getPageData(params: ListParams = {}): Promise<WorkspacePageData> {
    const result = await this.getAll(params);
    return {
      total: result.total,
      rows: result.items.map((customer) => ({
        id: customer.id,
        primary: customer.company,
        secondary: customer.name,
        reference: customer.email,
        activity: `Last order ${formatShortDate(customer.lastOrderAt)}`,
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

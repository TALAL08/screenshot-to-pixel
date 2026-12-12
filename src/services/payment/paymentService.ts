import { apiClient } from "@/services/api/apiClient";
import { apiConfig } from "@/services/api/apiConfig";
import { endpoints } from "@/services/api/endpoints";
import { demoPayments } from "@/services/demo/demoData";
import { paginateDemo } from "@/services/demo/list";
import type { ListParams, PaginatedResponse, WorkspacePageData } from "@/types/common.types";
import type { PaymentCreateRequest, PaymentDto } from "@/types/payment.types";
import { formatShortDate } from "@/utils/format";

export const paymentService = {
  getAll(params: ListParams = {}): Promise<PaginatedResponse<PaymentDto>> {
    if (apiConfig.baseUrl) return apiClient.get(endpoints.payments.list, { params });
    return Promise.resolve(paginateDemo(demoPayments, params));
  },

  async getPageData(params: ListParams = {}): Promise<WorkspacePageData> {
    const result = await this.getAll(params);
    return {
      total: result.total,
      rows: result.items.map((payment) => ({
        id: payment.id,
        primary: payment.reference,
        secondary: payment.partyName,
        reference: `${payment.partyType} · ${payment.method}`,
        activity: formatShortDate(payment.paymentDate),
        status: payment.status,
        amount: payment.amount,
      })),
    };
  },

  create(data: PaymentCreateRequest): Promise<PaymentDto> {
    return apiClient.post(endpoints.payments.list, data);
  },
};

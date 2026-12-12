import { apiClient } from "@/services/api/apiClient";
import { apiConfig } from "@/services/api/apiConfig";
import { endpoints } from "@/services/api/endpoints";
import {
  demoOutstandingReport,
  demoPurchaseReport,
  demoSalesReport,
} from "@/services/demo/demoData";
import type { ListParams, WorkspacePageData, WorkspaceListRow } from "@/types/common.types";
import type { ReportRowDto } from "@/types/common.types";
import { formatShortDate } from "@/utils/format";

function toRows(rows: ReportRowDto[]): WorkspaceListRow[] {
  return rows.map((row) => ({
    id: row.id,
    primary: row.label,
    secondary: row.detail,
    reference: row.label,
    activity: formatShortDate(row.date),
    status: row.status,
    amount: row.amount,
  }));
}

export const reportService = {
  getSales(params: ListParams = {}): Promise<ReportRowDto[]> {
    if (apiConfig.baseUrl) return apiClient.get(endpoints.reports.sales, { params });
    return Promise.resolve(demoSalesReport);
  },

  getPurchases(params: ListParams = {}): Promise<ReportRowDto[]> {
    if (apiConfig.baseUrl) return apiClient.get(endpoints.reports.purchases, { params });
    return Promise.resolve(demoPurchaseReport);
  },

  getOutstanding(params: ListParams = {}): Promise<ReportRowDto[]> {
    if (apiConfig.baseUrl) return apiClient.get(endpoints.reports.outstanding, { params });
    return Promise.resolve(demoOutstandingReport);
  },

  async getOverview(): Promise<WorkspacePageData> {
    const [sales, purchases, outstanding] = await Promise.all([
      this.getSales(),
      this.getPurchases(),
      this.getOutstanding(),
    ]);
    const rows = [
      ...toRows(outstanding),
      ...toRows(sales.slice(0, 2)),
      ...toRows(purchases.slice(0, 2)),
    ];
    return { total: rows.length, rows };
  },
};

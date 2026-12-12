import type { ListParams, PaginatedResponse } from "@/types/common.types";

export function paginateDemo<T>(
  items: readonly T[],
  params: ListParams = {},
): PaginatedResponse<T> {
  const requestedPage = params["page"];
  const requestedPageSize = params["pageSize"];
  const page = typeof requestedPage === "number" && requestedPage > 0 ? requestedPage : 1;
  const pageSize =
    typeof requestedPageSize === "number" && requestedPageSize > 0
      ? requestedPageSize
      : Math.max(items.length, 1);
  const start = (page - 1) * pageSize;

  return {
    items: items.slice(start, start + pageSize),
    total: items.length,
    page,
    pageSize,
  };
}

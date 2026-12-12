import { describe, expect, it } from "vitest";

import { paginateDemo } from "@/services/demo/list";
import { demoCustomers } from "@/services/demo/demoData";
import { formatAmount } from "@/utils/format";

describe("business workspace presentation helpers", () => {
  it("uses Pakistani rupees as the default display currency", () => {
    expect(formatAmount(1234.5)).toBe("PKR 1,234.5");
  });

  it("returns the requested page while preserving the total record count", () => {
    const page = paginateDemo(demoCustomers, { page: 2, pageSize: 2 });

    expect(page.items.map((customer) => customer.id)).toEqual(["cus-1029", "cus-1017"]);
    expect(page).toMatchObject({ total: 5, page: 2, pageSize: 2 });
  });
});

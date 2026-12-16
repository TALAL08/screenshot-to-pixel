export interface VendorDto {
  id: string;
  name: string;
  company: string | null;
  email: string | null;
  phone: string | null;
  status: "Active" | "Inactive";
  balanceDue: number;
  lastPurchaseAt: string;
}

export type VendorCreateRequest = Omit<VendorDto, "id">;

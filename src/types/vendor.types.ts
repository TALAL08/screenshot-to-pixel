export interface VendorDto {
  id: string;
  name: string;
  company: string;
  email: string;
  phone: string;
  status: "Active" | "Inactive";
  balanceDue: number;
  lastPurchaseAt: string;
}

export type VendorCreateRequest = Omit<VendorDto, "id">;

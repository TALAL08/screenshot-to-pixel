export interface CustomerDto {
  id: string;
  name: string;
  company: string | null;
  email: string | null;
  phone: string | null;
  status: "Active" | "Inactive";
  balanceDue: number;
  lastOrderAt: string;
}

export type CustomerCreateRequest = Omit<CustomerDto, "id">;

export interface CustomerDto {
  id: string;
  name: string;
  company: string;
  email: string;
  phone: string;
  status: "Active" | "Inactive";
  balanceDue: number;
  lastOrderAt: string;
}

export type CustomerCreateRequest = Omit<CustomerDto, "id">;

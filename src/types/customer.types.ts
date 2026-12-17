export interface CustomerDto {
  id: string;
  name: string;
  company: string | null;
  phone: string | null;
  status: "Active" | "Inactive";
  balanceDue: number;
}

export type CustomerCreateRequest = Omit<CustomerDto, "id">;

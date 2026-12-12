export interface PaymentDto {
  id: string;
  reference: string;
  partyName: string;
  partyType: "Customer" | "Vendor";
  paymentDate: string;
  method: "Bank transfer" | "Card" | "Cash" | "Cheque";
  status: "Completed" | "Pending" | "Failed";
  amount: number;
}

export interface PaymentCreateRequest {
  partyId: string;
  partyType: "Customer" | "Vendor";
  paymentDate: string;
  method: PaymentDto["method"];
  amount: number;
}

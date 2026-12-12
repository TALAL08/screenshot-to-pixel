export interface PurchaseDto {
  id: string;
  purchaseNumber: string;
  vendorId: string;
  vendorName: string;
  orderDate: string;
  expectedAt: string;
  itemCount: number;
  status: "Received" | "Ordered" | "Overdue" | "Draft";
  total: number;
}

export interface PurchaseCreateRequest {
  vendorId: string;
  orderDate: string;
  expectedAt: string;
  items: Array<{ productId: string; quantity: number; unitCost: number }>;
}

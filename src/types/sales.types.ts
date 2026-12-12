export interface SalesInvoiceDto {
  id: string;
  invoiceNumber: string;
  customerId: string;
  customerName: string;
  issueDate: string;
  dueDate: string;
  itemCount: number;
  status: "Paid" | "Pending" | "Overdue" | "Draft";
  total: number;
}

export interface SalesCreateRequest {
  customerId: string;
  issueDate: string;
  dueDate: string;
  items: Array<{ productId: string; quantity: number; unitPrice: number }>;
}

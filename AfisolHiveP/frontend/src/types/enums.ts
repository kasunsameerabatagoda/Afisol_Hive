export enum UserRole {
  Admin = 0,
  BusinessAnalyst = 1,
  Developer = 2,
  Sales = 3
}

export enum TaskWorkflowStatus {
  Open = 0,
  InProgress = 1,
  Review = 2,
  Done = 3
}

export enum TaskPriority {
  Low = 0,
  Normal = 1,
  High = 2
}

export enum ChatType {
  Direct = 0,
  Group = 1
}

export enum AgentTypeLabel {
  SystemAgent = 'System Agent',
  ExternalAiAgent = 'External AI Agent',
  Individual = 'Individual',
  EmployeeDelegate = 'Employee Delegate'
}

export enum AgentProviderLabel {
  AfisolAi = 'AFISOL AI',
  GoogleGemini = 'Google Gemini'
}

export enum AccessKeyStatusLabel {
  Active = 'Active',
  Revoked = 'Revoked',
  Expired = 'Expired'
}

export const USER_ROLE_LABELS: Record<UserRole, string> = {
  [UserRole.Admin]: 'ADMIN',
  [UserRole.BusinessAnalyst]: 'BUSINESS ANALYST',
  [UserRole.Developer]: 'DEVELOPER',
  [UserRole.Sales]: 'SALES'
};

export const USER_ROLE_COLORS: Record<UserRole, string> = {
  [UserRole.Admin]: '#19356b',
  [UserRole.BusinessAnalyst]: '#6e42f5',
  [UserRole.Developer]: '#1882ff',
  [UserRole.Sales]: '#d97706'
};

export const TASK_STATUS_LABELS: Record<TaskWorkflowStatus, string> = {
  [TaskWorkflowStatus.Open]: 'Open',
  [TaskWorkflowStatus.InProgress]: 'InProgress',
  [TaskWorkflowStatus.Review]: 'Review',
  [TaskWorkflowStatus.Done]: 'Done'
};

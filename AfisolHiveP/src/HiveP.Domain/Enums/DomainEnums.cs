namespace HiveP.Domain.Enums;

public enum PresenceStatus { Online, Away, Offline }
public enum ChatType { Direct, Group }
public enum ChatMemberRole { Owner, Admin, Member }
public enum MessageType { Text, Image, File, System }
public enum MessageDeliveryStatus { Sent, Delivered, Read }
public enum ScanStatus { Pending, Clean, Quarantined }
public enum UserRole { Admin, BusinessAnalyst, Developer, Sales }
public enum AgentKind { Bob, BusinessAnalyst, Sales, Reporting, Gemini }
public enum AgentType { SystemAgent, ExternalAiAgent }
public enum AgentProvider { AfisolAi, GoogleGemini }
public enum AccessKeyStatus { Active, Revoked, Expired }
public enum AgentToolAction { CreateTask, UpdateTask, DeleteTask, GetTaskDetails, SendMessage }
public enum TaskWorkflowStatus { Open, InProgress, Review, Done }
public enum TaskPriority { Low, Normal, High }

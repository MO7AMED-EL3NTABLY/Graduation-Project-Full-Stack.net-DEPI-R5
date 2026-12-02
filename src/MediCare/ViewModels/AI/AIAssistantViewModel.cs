namespace MVC.PL.ViewModels.AI
{
    public class AIAssistantViewModel
    {
        public string? MedicineName { get; set; }
        public string? Question { get; set; }

        public string? Answer { get; set; }
        public string? Overview { get; set; }
        public string? SideEffects { get; set; }
        public string? Warnings { get; set; }
        public string? Disclaimer { get; set; }

        public bool IsLoading { get; set; }

        public Guid PrescriptionMedicineId { get; set; }

    }
}
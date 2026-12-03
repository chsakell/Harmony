using Harmony.Client.Infrastructure.Models.Account;
using MudBlazor;


namespace Harmony.Client.Pages.Authentication
{
    public partial class Register
    {
        private bool _signingUp = false;
        private RegisterModel _registerUserModel = new();

        private async Task SubmitAsync()
        {
            _signingUp = true;

            var response = await _userManager.RegisterUserAsync(_registerUserModel.ToRequest());

            _signingUp = false;

            if (response.Succeeded)
            {
                _snackBar.Add(response.Messages[0], Severity.Success);
                _navigationManager.NavigateTo("/login");
                _registerUserModel = new RegisterModel();
            }
            else
            {
                foreach (var message in response.Messages)
                {
                    _snackBar.Add(message, Severity.Error);
                }
            }
        }

        private bool _passwordVisibility;
        private InputType _passwordInput = InputType.Password;
        private string _passwordInputIcon = Icons.Material.Filled.VisibilityOff;

        private void TogglePasswordVisibility()
        {
            if (_passwordVisibility)
            {
                _passwordVisibility = false;
                _passwordInputIcon = Icons.Material.Filled.VisibilityOff;
                _passwordInput = InputType.Password;
            }
            else
            {
                _passwordVisibility = true;
                _passwordInputIcon = Icons.Material.Filled.Visibility;
                _passwordInput = InputType.Text;
            }
        }
    }
}